using Hasana.Application.Activity;
using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Shifting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>A Selection that is assigned, triaged or passed on.</summary>
public sealed class SelectionHandsTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly DeadlockCount _deadlocks = new();
    private ArtAndEngineeringCast _cast = null!;
    private long _sketch;
    private long _ink;

    private TestWorkspace.Member Mona => _cast.Mona;

    private TestWorkspace.Member Lina => _cast.Lina;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtAndEngineeringCast.StartAsync(await TestWorkspace.StartIsolatedAsync(postgres, builder =>
        {
            HasanaServer.WebOnly(builder);
            builder.ConfigureTestServices(services => services.ConfigureDbContext<HasanaDbContext>(options => options.AddInterceptors(_deadlocks)));
        }));
        _sketch = await Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
        _ink = await Mona.QuickAddAsync(_cast.ProjectId, "Ink");
    }

    public ValueTask DisposeAsync() => _cast.DisposeAsync();

    [Fact]
    public async Task A_person_gets_every_task_with_an_entry_and_a_notice_for_each()
    {
        await SendAsync(_sketch, _ink);
        long frame = await Mona.QuickAddAsync(_cast.ProjectId, "Frame");
        await SendAsync(frame);
        await Lina.AssignAsync(frame, _cast.Omar.Id);
        int framed = await CountEntriesAsync(frame);

        await AssignAsync(Lina, new SelectionAssignmentForm { TaskIds = [_sketch, frame, _ink], PersonId = _cast.Omar.Id });

        foreach (long taskId in new[] { _sketch, frame, _ink })
            Assert.Equal((_cast.Omar.Id, "Engineering"), await HandsAsync(taskId));

        Assert.Equal(framed, await CountEntriesAsync(frame));
        Assert.Equal(3, await _cast.Workspace.ToldAsync(_cast.Omar, NoticeKind.Assigned));
    }

    [Fact]
    public async Task One_task_the_person_would_only_be_suggested_for_keeps_all_as_they_are()
    {
        await SendAsync(_sketch);

        SelectionRefusedException suggested = await RefusedAsync(() => AssignAsync(Mona, new SelectionAssignmentForm { TaskIds = [_ink], PersonId = _cast.Omar.Id }));
        Assert.Equal([new BlockingTask(_ink, "Ink", Refusal.AssigneeOnlySuggested)], suggested.Tasks);

        SelectionRefusedException refused = await RefusedAsync(() => AssignAsync(Lina, new SelectionAssignmentForm { TaskIds = [_sketch, _ink], PersonId = _cast.Omar.Id }));
        Assert.Equal([new BlockingTask(_ink, "Ink", Refusal.AssignmentNotAllowed)], refused.Tasks);
        Assert.Equal(refused.Tasks, (await Of(Lina).GetStandingAsync([_sketch, _ink], Ct)).BlockingOf(SelectionAction.Assign));
        Assert.Equal((null, "Engineering"), await HandsAsync(_sketch));
        Assert.Null((await Mona.Tasks.GetTaskAsync(_ink, Ct)).SuggestedAssignee);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => AssignAsync(Mona, new SelectionAssignmentForm { TaskIds = [_ink], PersonId = TestWorkspace.UNKNOWN_ID }));
    }

    [Fact]
    public async Task Only_people_every_task_can_be_given_to_are_offered_beside_each_team()
    {
        await SendAsync(_sketch);

        Assert.Equal([("Art", "Mona Al-Saud"), ("Engineering", "")], await OfferedAsync(Mona, _ink));
        Assert.Equal([("Art", ""), ("Engineering", "Lina Haddad, Omar Salem")], await OfferedAsync(Lina, _sketch));
        Assert.Empty(await OfferedAsync(Lina, _sketch, _ink));

        await AssignAsync(Mona, new SelectionAssignmentForm { TaskIds = [_ink], PersonId = Mona.Id });
        await AssignAsync(Lina, new SelectionAssignmentForm { TaskIds = [_sketch], PersonId = _cast.Omar.Id });
    }

    [Fact]
    public async Task A_team_alone_puts_all_in_its_Intake_and_nobody_leaves_each_with_its_own_team()
    {
        await Mona.AssignAsync(_sketch, Mona.Id);
        await Mona.AssignAsync(_ink, Mona.Id);
        await AssignAsync(Mona, new SelectionAssignmentForm { TaskIds = [_sketch, _ink] });
        Assert.Equal((null, "Art"), await HandsAsync(_sketch));
        Assert.Equal((null, "Art"), await HandsAsync(_ink));

        await AssignAsync(Mona, new SelectionAssignmentForm { TaskIds = [_sketch, _ink], TeamId = _cast.EngineeringId });

        Assert.Equal((null, "Engineering"), await HandsAsync(_sketch));
        Assert.Equal((null, "Engineering"), await HandsAsync(_ink));
        Assert.Equal(2, await _cast.Workspace.ToldAsync(Lina, NoticeKind.LandedInIntake));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_team_alone_or_nobody_also_takes_off_the_Suggested_assignee(bool isTeamNamed)
    {
        await Mona.AssignAsync(_ink, _cast.Omar.Id);
        Assert.Equal(_cast.Omar.Id, (await Mona.Tasks.GetTaskAsync(_ink, Ct)).SuggestedAssignee?.Id);

        await AssignAsync(Lina, new SelectionAssignmentForm { TaskIds = [_ink], TeamId = isTeamNamed ? _cast.EngineeringId : null });

        Assert.Equal((null, "Engineering"), await HandsAsync(_ink));
        Assert.Null((await Mona.Tasks.GetTaskAsync(_ink, Ct)).SuggestedAssignee);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Accepting_tasks_never_waits_in_a_circle_with_a_Date_change_of_a_task_one_of_them_blocks(bool isClaimed)
    {
        long rig = await Mona.QuickAddAsync(_cast.ProjectId, "Rig");
        long walk = await Mona.QuickAddAsync(_cast.ProjectId, "Walk");
        long run = await Mona.QuickAddAsync(_cast.ProjectId, "Run");
        DateOnly today = DateOnly.FromDateTime(_cast.Workspace.Server.Clock.GetUtcNow().Date);
        await _cast.Workspace.Server.Api<IDependencyService>(Mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = walk, OtherTaskId = rig, Direction = DependencyDirection.BlockedBy }, Ct);
        await Mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = rig, Date = today.AddDays(7) }, Ct);
        await SendAsync(rig, walk, run);
        await _cast.Workspace.AllowClaimingAsync(_cast.EngineeringId);

        (Refusal? dated, Refusal? accepted) = await _cast.Workspace.Server.InTurnAsync($"SELECT 1 FROM tasks WHERE id = {walk} FOR NO KEY UPDATE",
            (() => Of(Lina).ChangeDatesAsync(new SelectionDatesForm { TaskIds = [walk, run], Due = new DateUpdate(today.AddDays(30)) }, Ct),
                () => isClaimed ? Of(_cast.Omar).ClaimAsync([rig, run], Ct) : AssignAsync(Lina, new SelectionAssignmentForm { TaskIds = [rig, run], PersonId = _cast.Omar.Id })));

        Assert.Equal((null, null), (dated, accepted));
        Assert.Equal(0, _deadlocks.Count);
        Assert.Equal((_cast.Omar.Id, "Engineering"), await HandsAsync(rig));
        Assert.Equal((_cast.Omar.Id, "Engineering"), await HandsAsync(run));
        Assert.Equal(today.AddDays(7), (await Mona.Tasks.GetTaskAsync(rig, Ct)).DueDate);
    }

    [Fact]
    public async Task Accepting_a_task_that_moves_later_never_counts_the_dependents_of_one_that_stays()
    {
        await _cast.Workspace.Server.Api<IDependencyService>(Mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = _ink, OtherTaskId = _sketch, Direction = DependencyDirection.BlockedBy }, Ct);
        await AddLongChainAsync(_ink);
        long rig = await Mona.QuickAddAsync(_cast.ProjectId, "Rig");
        await Mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = rig, Date = DateOnly.FromDateTime(_cast.Workspace.Server.Clock.GetUtcNow().Date).AddDays(7) }, Ct);
        await SendAsync(rig, _sketch);

        await AssignAsync(Lina, new SelectionAssignmentForm { TaskIds = [rig, _sketch], PersonId = _cast.Omar.Id });

        Assert.Equal((_cast.Omar.Id, "Engineering"), await HandsAsync(rig));
        Assert.Equal((_cast.Omar.Id, "Engineering"), await HandsAsync(_sketch));
    }

    [Fact]
    public async Task A_team_that_turns_lead_only_while_an_assignment_waits_for_the_person_refuses_it()
    {
        TestWorkspace.Member rana = await _cast.Workspace.AddPersonToAsync("Rana Aziz", (_cast.ArtId, TeamRole.Member));
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        await using IDbContextTransaction policies = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM people WHERE id = {rana.Id} FOR UPDATE", Ct);
        Task<SelectionRefusedException> assigning = RefusedAsync(() => AssignAsync(Mona, new SelectionAssignmentForm { TaskIds = [_sketch, _ink], PersonId = rana.Id }));
        await _cast.Workspace.Server.WaitForBlockedAsync(1).WaitAsync(TimeSpan.FromSeconds(30), Ct);

        await db.Database.ExecuteSqlAsync($"UPDATE teams SET is_lead_only = true WHERE id = {_cast.ArtId}", Ct);
        await policies.CommitAsync(Ct);

        Assert.Equal([_sketch, _ink], (await assigning).Tasks.Select(task => task.TaskId));
        Assert.Null((await Mona.Tasks.GetTaskAsync(_sketch, Ct)).Assignee);
    }

    [Fact]
    public async Task Tasks_that_wait_in_an_Intake_are_forwarded_together()
    {
        await SendAsync(_sketch, _ink);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Of(Lina).ForwardAsync(new SelectionTeamForm { TaskIds = [_sketch], TeamId = TestWorkspace.UNKNOWN_ID }, Ct));
        await Of(Lina).ForwardAsync(new SelectionTeamForm { TaskIds = [_sketch, _ink], TeamId = _cast.ArtId }, Ct);

        Assert.Equal((null, "Art"), await HandsAsync(_sketch));
        Assert.Equal((null, "Art"), await HandsAsync(_ink));
    }

    [Fact]
    public async Task Tasks_that_wait_in_an_Intake_are_claimed_together_only_where_the_team_lets_its_people_claim()
    {
        await SendAsync(_sketch, _ink);
        BlockingTask[] blocking = [new(_sketch, "Sketch", Refusal.ClaimNotAllowed), new(_ink, "Ink", Refusal.ClaimNotAllowed)];
        SelectionStanding standing = await Of(_cast.Omar).GetStandingAsync([_sketch, _ink], Ct);
        Assert.Equal(blocking, standing.BlockingOf(SelectionAction.Claim));
        Assert.False(standing.IsAllowedBySome(SelectionAction.Claim));
        Assert.Equal(blocking, (await RefusedAsync(() => Of(_cast.Omar).ClaimAsync([_sketch, _ink], Ct))).Tasks);

        await _cast.Workspace.AllowClaimingAsync(_cast.EngineeringId);
        Assert.Empty((await Of(_cast.Omar).GetStandingAsync([_sketch, _ink], Ct)).BlockingOf(SelectionAction.Claim));
        await Of(_cast.Omar).ClaimAsync([_sketch, _ink], Ct);

        Assert.Equal((_cast.Omar.Id, "Engineering"), await HandsAsync(_sketch));
        Assert.Equal((_cast.Omar.Id, "Engineering"), await HandsAsync(_ink));
    }

    [Fact]
    public async Task Declining_gives_every_task_the_reason_and_tells_the_Requester_of_each()
    {
        await SendAsync(_sketch, _ink);
        long frame = await Mona.QuickAddAsync(_cast.ProjectId, "Frame");
        SelectionRefusedException refused = await RefusedAsync(() => DeclineAsync("Not this year", _sketch, frame));
        Assert.Equal([new BlockingTask(frame, "Frame", Refusal.NotInIntake)], refused.Tasks);
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingDeclineReason, () => DeclineAsync(" ", _sketch));

        await DeclineAsync("Not this year", _sketch, _ink);

        foreach (long taskId in new[] { _sketch, _ink })
        {
            Assert.Equal(WorkStatus.Rejected, (await Mona.Tasks.GetTaskAsync(taskId, Ct)).Status);
            Assert.Equal("Not this year", Assert.Single(await HistoryAsync(taskId), entry => entry.Kind == ActivityKind.Declined).To);
        }

        Assert.Equal(2, await _cast.Workspace.ToldAsync(Mona, NoticeKind.Declined));
    }

    [Fact]
    public async Task Only_the_assignee_of_every_task_returns_them_with_one_note_or_hands_them_off()
    {
        await SendAsync(_sketch, _ink);
        await Lina.AssignAsync(_sketch, _cast.Omar.Id);
        SelectionReturnForm returned = new() { TaskIds = [_sketch, _ink], Note = "We lack the brief" };
        BlockingTask[] blocking = [new(_ink, "Ink", Refusal.NotTheAssignee)];
        Assert.Equal(blocking, (await RefusedAsync(() => Of(_cast.Omar).ReturnToIntakeAsync(returned, Ct))).Tasks);
        SelectionStanding standing = await Of(_cast.Omar).GetStandingAsync([_sketch, _ink], Ct);
        Assert.Equal(blocking, standing.BlockingOf(SelectionAction.ReturnToIntake));
        Assert.Equal(blocking, standing.BlockingOf(SelectionAction.HandOff));

        await Lina.AssignAsync(_ink, _cast.Omar.Id);
        await Of(_cast.Omar).ReturnToIntakeAsync(returned, Ct);
        Assert.Equal((null, "Engineering"), await HandsAsync(_sketch));
        Assert.Equal((null, "Engineering"), await HandsAsync(_ink));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingNote, () => Of(_cast.Omar).ReturnToIntakeAsync(new SelectionReturnForm { TaskIds = [_sketch] }, Ct));

        await AssignAsync(Lina, new SelectionAssignmentForm { TaskIds = [_sketch, _ink], PersonId = _cast.Omar.Id });
        await Of(_cast.Omar).HandOffAsync(new SelectionTeamForm { TaskIds = [_sketch, _ink], TeamId = _cast.ArtId }, Ct);
        Assert.Equal((null, "Art"), await HandsAsync(_sketch));
        Assert.Equal((null, "Art"), await HandsAsync(_ink));
    }

    [Fact]
    public async Task A_task_that_someone_took_since_the_standing_was_read_is_named_and_none_changes()
    {
        await SendAsync(_sketch, _ink);
        await _cast.Workspace.AllowClaimingAsync(_cast.EngineeringId);
        Assert.Empty((await Of(_cast.Omar).GetStandingAsync([_sketch, _ink], Ct)).BlockingOf(SelectionAction.Claim));
        await Lina.AssignAsync(_ink, Lina.Id);

        SelectionRefusedException refused = await RefusedAsync(() => Of(_cast.Omar).ClaimAsync([_sketch, _ink], Ct));

        Assert.Equal([new BlockingTask(_ink, "Ink", Refusal.NotInIntake)], refused.Tasks);
        Assert.Equal((null, "Engineering"), await HandsAsync(_sketch));
    }

    private static Task<SelectionRefusedException> RefusedAsync(Func<Task> call) => Assert.ThrowsAsync<SelectionRefusedException>(call);

    private ISelectionService Of(TestWorkspace.Member member) => _cast.Workspace.Server.Api<ISelectionService>(member.Browser);

    /// <summary>Each team <paramref name="member" /> is offered for the tasks, with the names of its people.</summary>
    private async Task<IEnumerable<(string Team, string People)>> OfferedAsync(TestWorkspace.Member member, params long[] taskIds) =>
        (await Of(member).GetAssigneesAsync(taskIds, Ct)).Select(team => (team.Name, string.Join(", ", team.People.Select(person => person.Name))));

    private Task AssignAsync(TestWorkspace.Member member, SelectionAssignmentForm form) => Of(member).AssignAsync(form, Ct);

    private Task DeclineAsync(string reason, params long[] taskIds) => Of(Lina).DeclineAsync(new SelectionDeclineForm { TaskIds = [.. taskIds], Reason = reason }, Ct);

    /// <summary>Has more tasks wait on <paramref name="blockingId" />, one after another, than a shift follows.</summary>
    private async Task AddLongChainAsync(long blockingId)
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        for (int step = 0; step <= HeldDownstream.MAX_DEPTH; step++)
        {
            long next = await Mona.QuickAddAsync(_cast.ProjectId, $"Step {step}");
            db.Dependencies.Add(new Dependency { BlockingTaskId = blockingId, BlockedTaskId = next, Type = DependencyType.FinishToStart });
            blockingId = next;
        }

        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Has Mona ask Engineering for the tasks.</summary>
    private async Task SendAsync(params long[] taskIds)
    {
        foreach (long taskId in taskIds)
            await Mona.AssignTeamAsync(taskId, _cast.EngineeringId);
    }

    private async Task<(long? PersonId, string? Team)> HandsAsync(long taskId)
    {
        TaskDetail task = await Mona.Tasks.GetTaskAsync(taskId, Ct);
        return (task.Assignee?.Id, task.AssigneeTeam?.Name);
    }

    private Task<IReadOnlyList<ActivityView>> HistoryAsync(long taskId) => _cast.Workspace.Server.Api<ITaskActivityService>(Mona.Browser).GetActivityAsync(taskId, Ct);

    private async Task<int> CountEntriesAsync(long taskId) => (await HistoryAsync(taskId)).Count;
}
