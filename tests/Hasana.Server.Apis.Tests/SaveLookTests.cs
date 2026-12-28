using Hasana.Application.Goals;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Rules;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>How often a save looks through every tracked row for changes, and that what its interceptors change is found.</summary>
public sealed class SaveLookTests(PostgresContainer postgres) : IAsyncLifetime
{
    /// <summary>The look a save begins with and the one EF Core ends its preparation with.</summary>
    private const int LOOKS_OF_A_PLAIN_SAVE = 2;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private StudioCast _cast = null!;

    public async ValueTask InitializeAsync() => _cast = await StudioCast.StartAsync(postgres);

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task A_save_that_renames_a_task_looks_for_changes_twice() =>
        await AssertPlainAsync(async db => (await ReadTaskAsync(db)).Name = "Ink the hero");

    [Fact]
    public async Task A_save_that_gives_a_task_in_no_section_to_someone_looks_for_changes_twice() =>
        await AssertPlainAsync(async db => (await ReadTaskAsync(db)).AssigneeId = _cast.Huda.Id);

    [Fact]
    public async Task A_save_that_adds_a_member_who_asked_for_no_access_looks_for_changes_twice() =>
        await AssertPlainAsync(db =>
        {
            db.TeamMemberships.Add(new TeamMembership { TeamId = _cast.ArtId, PersonId = _cast.Omar.Id, Role = TeamRole.Member });
            return Task.CompletedTask;
        });

    [Fact]
    public async Task Rules_started_on_several_tasks_are_queued_in_one_save()
    {
        long[] taskIds = [_cast.TaskId, await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ink the hero"), await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Colour the hero")];
        await using AsyncServiceScope scope = _cast.Workspace.Server.Services.CreateAsyncScope();
        HasanaDbContext db = scope.ServiceProvider.GetRequiredService<HasanaDbContext>();
        IRuleQueue queue = scope.ServiceProvider.GetRequiredService<IRuleQueue>();
        RuleStart[] starts = taskIds.Select(id => new RuleStart(id, new Rule { Id = TestWorkspace.UNKNOWN_ID })).ToArray();

        Assert.Equal(LOOKS_OF_A_PLAIN_SAVE, await LooksOfAsync(db, () => queue.AddAsync(starts, RuleCause.DAY, Ct)));

        Assert.Equal(taskIds.Length, db.Jobs.Local.Count);
    }

    [Fact]
    public async Task Clearing_a_Goal_owner_who_leaves_reaches_the_goal_list()
    {
        IGoalService goals = _cast.Workspace.Server.Api<IGoalService>(_cast.Lina.Browser);
        GoalPeriod period = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1);
        long goal = await goals.CreateGoalAsync(new NewGoalForm { Name = "Double installs", TeamId = _cast.ArtId, Period = period }, Ct);
        await goals.SetOwnerAsync(new GoalOwnerForm { GoalId = goal, PersonId = _cast.Mona.Id }, Ct);
        await WaitForAsync(LiveItem.GoalList, 2);

        await _cast.Lina.Teams.RemoveMemberAsync(_cast.ArtId, _cast.Mona.Id, Ct);

        await WaitForAsync(LiveItem.GoalList, 3);
    }

    [Fact]
    public async Task A_notice_that_takes_over_an_earlier_item_reaches_the_Inbox_from_a_save_without_a_transaction()
    {
        LiveItem inbox = new(LiveItemKind.Inbox, _cast.Lina.Id);
        await TellStatusLateAsync();
        await WaitForAsync(inbox, 1);

        await TellStatusLateAsync();

        await WaitForAsync(inbox, 2);
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.Equal(1, await db.InboxItems.CountAsync(item => item.RecipientId == _cast.Lina.Id && item.Kind == NoticeKind.StatusLate, Ct));
    }

    /// <summary>Waits until <paramref name="item" /> was published <paramref name="times" /> times since the test began.</summary>
    private Task WaitForAsync(LiveItem item, int times) => _cast.Workspace.Server.Changes.WaitForAsync(items => items.Count(published => published == item) == times, Ct);

    private Task<TaskItem> ReadTaskAsync(HasanaDbContext db) => db.Tasks.SingleAsync(task => task.Id == _cast.TaskId, Ct);

    /// <summary>Tells Lina that the project's status is late, one second after she was last told anything.</summary>
    private async Task TellStatusLateAsync()
    {
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
        await using AsyncServiceScope scope = _cast.Workspace.Server.Services.CreateAsyncScope();
        HasanaDbContext db = scope.ServiceProvider.GetRequiredService<HasanaDbContext>();
        Person lina = await db.People.AsNoTracking().SingleAsync(person => person.Id == _cast.Lina.Id, Ct);
        Notice notice = new() { Kind = NoticeKind.StatusLate, ActorId = null, ProjectId = _cast.ProjectId, At = _cast.Workspace.Server.Clock.GetUtcNow() };
        scope.ServiceProvider.GetRequiredService<IGatheredNotices>().Add(notice, [lina]);
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Asserts that saving what <paramref name="change" /> does takes the looks of a plain save, and saves it.</summary>
    private async Task AssertPlainAsync(Func<HasanaDbContext, Task> change)
    {
        await using AsyncServiceScope scope = _cast.Workspace.Server.Services.CreateAsyncScope();
        HasanaDbContext db = scope.ServiceProvider.GetRequiredService<HasanaDbContext>();
        await change(db);

        Assert.Equal(LOOKS_OF_A_PLAIN_SAVE, await LooksOfAsync(db, async () => Assert.NotEqual(0, await db.SaveChangesAsync(Ct))));
    }

    /// <summary>How often <paramref name="act" /> looks through every row <paramref name="db" /> tracks.</summary>
    private static async Task<int> LooksOfAsync(HasanaDbContext db, Func<Task> act)
    {
        int looks = 0;
        db.ChangeTracker.DetectingAllChanges += Count;
        try
        {
            await act();
        }
        finally
        {
            db.ChangeTracker.DetectingAllChanges -= Count;
        }

        return looks;

        void Count(object? sender, DetectChangesEventArgs change) => looks++;
    }
}
