using Hasana.Application.Goals;
using Hasana.Application.Inbox;
using Hasana.Application.Projects;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     A goal of Art, under Studio, measured from 0 to 200 hours and owned by Mona, and an Organisation goal without a measure owned by Omar: Lina leads Art, Mona is a member of
///     it, Omar is a member of Air and Huda belongs to Air too.
/// </summary>
public abstract class GoalStatusUpdateTestsBase(PostgresContainer postgres, bool hasOwnAdmin = false) : IAsyncLifetime
{
    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected TestWorkspace Workspace { get; private set; } = null!;

    private protected TestWorkspace.Member Lina { get; private set; } = null!;

    private protected TestWorkspace.Member Mona { get; private set; } = null!;

    private protected TestWorkspace.Member Omar { get; private set; } = null!;

    private protected TestWorkspace.Member Huda { get; private set; } = null!;

    /// <summary>The id of the team above Art.</summary>
    protected long Studio { get; private set; }

    /// <summary>The id of the team Lina leads.</summary>
    protected long Art { get; private set; }

    /// <summary>The id of Art's goal.</summary>
    protected long Goal { get; private set; }

    /// <summary>The id of the Organisation goal.</summary>
    protected long OrganisationGoal { get; private set; }

    public async ValueTask InitializeAsync()
    {
        Workspace = await (hasOwnAdmin ? TestWorkspace.StartAloneAsync(postgres) : TestWorkspace.StartAsync(postgres));
        Studio = await Workspace.CreateTeamAsync("Studio");
        Art = await Workspace.CreateTeamAsync("Art", Studio);
        long air = await Workspace.CreateTeamAsync("Air");
        Lina = await Workspace.AddPersonToAsync("Lina Haddad", (Art, TeamRole.Lead));
        Mona = await Workspace.AddPersonToAsync("Mona Al-Saud", (Art, TeamRole.Member));
        Omar = await Workspace.AddPersonToAsync("Omar Nasser", (air, TeamRole.Member));
        Huda = await Workspace.AddPersonToAsync("Huda Karim", (air, TeamRole.Member));
        GoalPeriod period = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1);
        Goal = await Goals(Lina).CreateGoalAsync(new NewGoalForm { Name = "Grow signups", TeamId = Art, Period = period }, Ct);
        OrganisationGoal = await Goals(Workspace.Admin).CreateGoalAsync(new NewGoalForm { Name = "Enter Egypt", Period = period }, Ct);
        await Goals(Lina).SetOwnerAsync(new GoalOwnerForm { GoalId = Goal, PersonId = Mona.Id }, Ct);
        await Goals(Workspace.Admin).SetOwnerAsync(new GoalOwnerForm { GoalId = OrganisationGoal, PersonId = Omar.Id }, Ct);
        await Progress(Lina).SetMeasureAsync(new GoalMeasureForm { GoalId = Goal, Kind = GoalMeasureKind.Number, Unit = "hours", Start = 0, Target = 200, Seen = GoalMeasure.NONE }, Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await Workspace.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    protected static NewGoalStatusUpdateForm Reporting((long GoalId, GoalStatus Value) report, string title = "Week one") => new() { GoalId = report.GoalId, Value = report.Value, Title = title };

    private protected IGoalService Goals(TestWorkspace.Member member) => Workspace.Server.Api<IGoalService>(member.Browser);

    private protected IGoalProgressService Progress(TestWorkspace.Member member) => Workspace.Server.Api<IGoalProgressService>(member.Browser);

    private protected IGoalStatusUpdateService Updates(TestWorkspace.Member member) => Workspace.Server.Api<IGoalStatusUpdateService>(member.Browser);

    private protected Task CloseAsync(TestWorkspace.Member member, (long GoalId, GoalStatus Result) closing) =>
        Updates(member).CloseAsync(new GoalClosingForm { GoalId = closing.GoalId, Result = closing.Result }, Ct);

    /// <summary>Sets the current value of Art's goal as Mona.</summary>
    private protected async Task SetValueAsync(decimal number) =>
        await Progress(Mona).SetValueAsync(new GoalValueForm { GoalId = Goal, Line = (await Progress(Mona).GetProgressAsync(Goal, Ct)).Line, Number = number }, Ct);

    /// <summary>The form that gives an update, as <paramref name="member" /> now reads it, another status.</summary>
    private protected async Task<GoalStatusUpdateEditForm> EditingAsync(TestWorkspace.Member member, (long UpdateId, GoalStatus Value) change)
    {
        GoalStatusUpdateView seen = await Updates(member).GetStatusUpdateAsync(change.UpdateId, Ct);
        return new GoalStatusUpdateEditForm
        {
            StatusUpdateId = change.UpdateId,
            Value = change.Value,
            Title = seen.Summary.Title,
            CurrentProgress = seen.CurrentProgress,
            NextSteps = seen.NextSteps,
            Previous = StatusUpdateContent<GoalStatus>.Of(seen),
        };
    }

    /// <summary>The status of the goal with <paramref name="goalId" /> and whether it is closed, as its page shows them.</summary>
    private protected async Task<(GoalStatus? Status, bool IsClosed)> StandingAsync(long goalId)
    {
        GoalDetail goal = await Goals(Huda).GetGoalAsync(goalId, Ct);
        return (goal.Status, goal.IsClosed);
    }

    /// <summary>What <paramref name="member" /> was told of goals but for being named an owner, latest first, without the marks that isolate names.</summary>
    private protected async Task<IReadOnlyList<(NoticeKind Kind, string Text)>> ToldAsync(TestWorkspace.Member member) =>
        (await Workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.Activity, Ct)).Where(item => item.Kind != NoticeKind.NamedGoalOwner)
        .Select(item => (item.Kind, item.Text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty))).ToList();

    private protected async Task<IReadOnlyList<GoalActivityKind>> ActivityAsync(long goalId) => (await Goals(Huda).GetActivityAsync(goalId, Ct)).Select(entry => entry.Kind).ToList();
}
