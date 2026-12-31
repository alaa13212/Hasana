using Hasana.Application.Goals;
using Hasana.Application.Import;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Application.Workload;
using Hasana.Server.Apis.SignIn;
using Microsoft.AspNetCore.Connections.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;

namespace Hasana.Server.Apis.LiveUpdates;

/// <summary>
///     The hub a signed-in browser joins to hear that items it shows changed; it names the item and nothing more. A connection
///     closes before its session is due a re-check, and the browser returns with a new one.
/// </summary>
internal sealed class ChangesHub(IHttpContextAccessor accessor, IWatchRights rights, IProjectService projects, IIntakeService intake, IAsanaImportService import, IAsanaMappingService mapping, IWorkloadService workload, ITeamService teams, IPortfolioService portfolios, IGoalService goals, IRuleService rules, ICurrentSession session, IRecentChanges recent, TimeProvider clock) : Hub
{
    private const string WATCH_REFUSED = "This item cannot be watched.";

    /// <summary>The key of the connection's <see cref="ConnectionWatches" /> among its <see cref="HubCallerContext.Items" />.</summary>
    private static readonly object WATCHES_KEY = new();

    private ConnectionWatches Watches => (ConnectionWatches)Context.Items[WATCHES_KEY]!;

    /// <summary>
    ///     Closes the connection at a random moment, at most <see cref="SessionRecheck.EARLY_WINDOW" /> before its session is due a
    ///     re-check, telling the client that it may return. One due within that time closes when it is due.
    /// </summary>
    public override Task OnConnectedAsync()
    {
        Context.Items[WATCHES_KEY] = new ConnectionWatches(Context.ConnectionId);
        TimeSpan untilRecheck = CookieSession.GetRecheckDue(Context.GetHttpContext()!) - clock.GetUtcNow();
        TimeSpan life = LifeOf(untilRecheck);
        IConnectionLifetimeNotificationFeature connection = Context.Features.GetRequiredFeature<IConnectionLifetimeNotificationFeature>();
        ITimer closing = clock.CreateTimer(_ => connection.RequestClose(), null, life, Timeout.InfiniteTimeSpan);
        Context.ConnectionAborted.Register(closing.Dispose);
        return Task.CompletedTask;
    }

    /// <summary>
    ///     Starts sending this connection a message whenever <paramref name="item" /> changes, when the person can read it
    ///     and the connection has room for it; otherwise throws a <see cref="HubException" /> that says nothing about the item.
    /// </summary>
    [HubMethodName(LiveUpdateMessages.WATCH)]
    public async Task WatchAsync(LiveItem item)
    {
        await RequireReadableAsync(item);
        if ((await Watches.JoinAsync(Groups, [item])).Count == 0)
            throw new HubException(WATCH_REFUSED);
    }

    /// <summary>As <see cref="WatchAsync" />; whether <paramref name="item" /> may have changed since the browser began to read it <paramref name="readAgo" /> ago.</summary>
    [HubMethodName(LiveUpdateMessages.WATCH_READ)]
    public async Task<bool> WatchReadAsync(LiveItem item, TimeSpan readAgo)
    {
        await WatchAsync(item);
        return recent.NamedWithin(readAgo, [item]).Count > 0;
    }

    /// <summary>Stops sending this connection messages about <paramref name="item" />.</summary>
    [HubMethodName(LiveUpdateMessages.UNWATCH)]
    public Task UnwatchAsync(LiveItem item) => Watches.LeaveAsync(Groups, [item]);

    /// <summary>
    ///     As <see cref="WatchAsync" /> for each item of <paramref name="list" />: starts sending messages about those the person can
    ///     read and the connection has room for, and answers with the others, and with those that may have changed since the browser read them.
    /// </summary>
    [HubMethodName(LiveUpdateMessages.WATCH_ALL)]
    public async Task<WatchAnswer> WatchAllAsync(WatchList list)
    {
        RequireList(list.Items);
        accessor.HttpContext = Context.GetHttpContext();
        IReadOnlySet<LiveItem> watchable = await rights.WatchableAmongAsync(list.Items, Context.ConnectionAborted);
        IReadOnlySet<LiveItem> watched = await Watches.JoinAsync(Groups, list.Items.Where(watchable.Contains));
        return new WatchAnswer(list.Items.Where(item => !watched.Contains(item)).ToList(), list.ReadAgo is { } readAgo ? recent.NamedWithin(readAgo, watched) : []);
    }

    /// <summary>Stops sending this connection messages about each of <paramref name="items" />.</summary>
    [HubMethodName(LiveUpdateMessages.UNWATCH_ALL)]
    public Task UnwatchAllAsync(IReadOnlyList<LiveItem> items)
    {
        RequireList(items);
        return Watches.LeaveAsync(Groups, items);
    }

    /// <summary>Refuses more than <see cref="LiveUpdateMessages.MAX_ITEMS" /> items and any that is not <see cref="LiveItem.IsWatchedInLists" />.</summary>
    private static void RequireList(IReadOnlyList<LiveItem> items)
    {
        if (items.Count > LiveUpdateMessages.MAX_ITEMS || items.Any(item => !item.IsWatchedInLists()))
            throw new HubException(WATCH_REFUSED);
    }

    /// <summary>How long a connection stays open whose session is due a re-check in <paramref name="untilRecheck" />.</summary>
    private static TimeSpan LifeOf(TimeSpan untilRecheck)
    {
        if (untilRecheck > SessionRecheck.EARLY_WINDOW)
            return untilRecheck * (1 - Random.Shared.NextDouble() * (SessionRecheck.EARLY_WINDOW / SessionRecheck.INTERVAL));

        return untilRecheck > TimeSpan.Zero ? untilRecheck : TimeSpan.Zero;
    }

    private async Task RequireReadableAsync(LiveItem item)
    {
        accessor.HttpContext = Context.GetHttpContext();
        try
        {
            await ReadAsync(item);
        }
        catch (RefusedException)
        {
            throw new HubException(WATCH_REFUSED);
        }
    }

    private Task ReadAsync(LiveItem item) => item.Kind switch
    {
        LiveItemKind.ProjectList when item == LiveItem.ProjectList => projects.GetProjectsAsync(Context.ConnectionAborted),
        LiveItemKind.Project or LiveItemKind.ProjectFields or LiveItemKind.ProjectTags => rights.RequireProjectAsync(item.Id, Context.ConnectionAborted),
        LiveItemKind.Task => rights.RequireTaskAsync(item.Id, Context.ConnectionAborted),
        LiveItemKind.Intake => intake.GetIntakeAsync(new IntakeQuery { TeamId = item.Id }, Context.ConnectionAborted),
        LiveItemKind.Workload => workload.GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfTeam(item.Id), Weeks = 1 }, Context.ConnectionAborted),
        LiveItemKind.TeamCalendar => teams.GetMembersAsync(item.Id, Context.ConnectionAborted),
        LiveItemKind.PortfolioWorkload => workload.GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfPortfolio(item.Id), Weeks = 1 }, Context.ConnectionAborted),
        LiveItemKind.PortfolioList when item == LiveItem.PortfolioList => portfolios.GetPortfoliosAsync(Context.ConnectionAborted),
        LiveItemKind.Portfolio => portfolios.GetPortfolioAsync(item.Id, Context.ConnectionAborted),
        LiveItemKind.GoalList when item == LiveItem.GoalList => goals.GetGoalsAsync(new GoalsQuery(), Context.ConnectionAborted),
        LiveItemKind.Goal => goals.GetGoalAsync(item.Id, Context.ConnectionAborted),
        LiveItemKind.RuleRuns => rules.GetRulesAsync(item.Id, Context.ConnectionAborted),
        LiveItemKind.IntakeRules => rules.GetIntakeRulesAsync(item.Id, Context.ConnectionAborted),
        LiveItemKind.Import when item == LiveItem.Import => import.GetAsync(Context.ConnectionAborted),
        LiveItemKind.ImportMapping when item == LiveItem.ImportMapping => mapping.GetAsync(new AsanaMappingQuery(), Context.ConnectionAborted),
        LiveItemKind.PersonPictures when item == LiveItem.PersonPictures => Task.CompletedTask,
        LiveItemKind.DailyRoutineSettings when item == LiveItem.DailyRoutineSettings => Task.CompletedTask,
        LiveItemKind.Drafts or LiveItemKind.Inbox or LiveItemKind.MyWork or LiveItemKind.SavedSearches or LiveItemKind.Pins or LiveItemKind.HomePage or LiveItemKind.PrivateNotes or LiveItemKind.DailyRoutine or LiveItemKind.MyRules when item.Id == session.PersonId && !session.IsAgent => Task.CompletedTask,
        _ => throw new HubException(WATCH_REFUSED),
    };
}
