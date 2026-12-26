using Hasana.Application.Deletion;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Forms;
using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a team may do with an Outside request, who becomes its Requester, and what it leaves out.</summary>
[Collection<OrganisationTests>]
public sealed class OutsideTriageTests(PostgresContainer postgres) : PublicFormTestsBase(postgres)
{
    private static readonly DateOnly TODAY = new(2026, 12, 14);

    [Fact]
    public async Task The_Intake_row_is_marked_Outside_also_once_it_has_a_Requester()
    {
        long task = await ReceiveAsync();
        long typed = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Mona.AssignTeamAsync(typed, Cast.ArtId);

        Assert.Equal([(task, true), (typed, false)], (await RowsAsync(Cast.Dina, Cast.ArtId)).Select(row => (row.Id, row.IsOutside)));

        await ForwardToStudioAsync(task);

        IntakeRow forwarded = Assert.Single(await RowsAsync(Cast.Lina, Cast.StudioId), row => row.Id == task);
        Assert.Equal((true, "Dina Saleh"), (forwarded.IsOutside, forwarded.Requester?.Name));
        TaskDetail read = await ReadAsync(task);
        Assert.Equal((true, "Dina Saleh", true), (read.IsOutside, read.Requester?.Name, read.Followers.Any(follower => follower.Id == Cast.Dina.Id)));
        await Intake(Cast.Lina).AskRequesterAsync(new AskRequesterForm { TaskId = task, Question = "Which size?" }, Ct);
        Assert.Equal(1, await Cast.Workspace.ToldAsync(Cast.Dina, NoticeKind.QuestionAsked));
    }

    [Fact]
    public async Task Nobody_can_be_asked_while_there_is_no_Requester()
    {
        long task = await ReceiveAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.NoRequester, () => Intake(Cast.Dina).AskRequesterAsync(new AskRequesterForm { TaskId = task, Question = "Which size?" }, Ct));
    }

    [Fact]
    public async Task Declining_and_merging_work_and_tell_nobody()
    {
        long declined = await ReceiveAsync();
        long merged = await ReceiveAsync();
        long original = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "The banner");
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingDeclineReason, () => Intake(Cast.Dina).DeclineAsync(new DeclineForm { TaskId = declined }, Ct));
        int before = await CountNoticesAsync();

        await Intake(Cast.Dina).DeclineAsync(new DeclineForm { TaskId = declined, Reason = "Out of scope" }, Ct);
        await Intake(Cast.Dina).MergeAsync(new MergeDuplicateForm { TaskId = merged, OriginalId = original }, Ct);

        Assert.Equal([WorkStatus.Rejected, WorkStatus.Rejected], new[] { (await ReadAsync(declined)).Status, (await ReadAsync(merged)).Status });
        Assert.Equal(before, await CountNoticesAsync());
    }

    [Fact]
    public async Task Whoever_later_hands_it_off_becomes_the_Requester_and_no_later_sender_replaces_them()
    {
        long design = await Cast.Workspace.CreateTeamAsync("Design");
        TestWorkspace.Member huda = await Cast.Workspace.AddPersonToAsync("Huda Karim", (Cast.StudioId, TeamRole.Member));
        long task = await ReceiveAsync();
        await Cast.Dina.AssignAsync(task, Cast.Mona.Id);
        Assert.Null((await ReadAsync(task)).Requester);

        await Cast.Mona.HandOffAsync(task, Cast.StudioId);
        Assert.Equal("Mona Al-Saud", (await ReadAsync(task)).Requester?.Name);

        await Cast.Lina.AssignAsync(task, huda.Id);
        await huda.HandOffAsync(task, design);
        Assert.Equal("Mona Al-Saud", (await ReadAsync(task)).Requester?.Name);
    }

    [Fact]
    public async Task Whoever_gives_it_straight_to_someone_in_another_team_becomes_the_Requester_and_undoing_that_takes_it_back()
    {
        TestWorkspace.Member huda = await Cast.Workspace.AddPersonToAsync("Huda Karim", (Cast.StudioId, TeamRole.Member));
        long task = await ReceiveAsync();

        AssignmentChangeResult assigned = await Cast.Lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, PersonId = huda.Id, TeamId = Cast.StudioId }, Ct);
        TaskDetail given = await ReadAsync(task);
        Assert.Equal(("Huda Karim", "Lina Farouk"), (given.Assignee?.Name, given.Requester?.Name));

        await Cast.Lina.Undo.UndoAsync(assigned.UndoToken!.Value, Ct);
        TaskDetail undone = await ReadAsync(task);
        Assert.Equal((null, null, "Art"), (undone.Assignee?.Name, undone.Requester?.Name, undone.AssigneeTeam?.Name));
    }

    [Fact]
    public async Task Sending_it_to_its_own_teams_Intake_makes_nobody_the_Requester()
    {
        long unassigned = await ReceiveAsync(FormTarget.NOBODY);
        await Cast.Mona.AssignTeamAsync(unassigned, Cast.ArtId);

        long returned = await ReceiveAsync();
        await Cast.Dina.AssignAsync(returned, Cast.Mona.Id);
        await Cast.Mona.ReturnAsync(returned, "Too busy");
        await Cast.Dina.AssignAsync(returned, Cast.Mona.Id);
        await Cast.Dina.AssignTeamAsync(returned, Cast.ArtId);

        foreach (long task in new[] { unassigned, returned })
        {
            TaskDetail read = await ReadAsync(task);
            Assert.Equal((null, null, "Art"), (read.Requester?.Name, read.Assignee?.Name, read.AssigneeTeam?.Name));
        }
    }

    [Fact]
    public async Task Whoever_may_change_it_changes_its_Requested_date_until_it_has_a_Requester()
    {
        long task = await ReceiveAsync();
        await RequestAsync(Cast.Mona);
        await RequestAsync(Cast.Dina);
        await TestWorkspace.AssertRefusedAsync(Refusal.RequestedDateNotAllowed, () => RequestAsync(Cast.Omar));

        await ForwardToStudioAsync(task);
        Assert.NotNull(await TestWorkspace.OutcomeAsync(() => RequestAsync(Cast.Mona)));
        await RequestAsync(Cast.Dina);

        Task RequestAsync(TestWorkspace.Member member) => member.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = task, Date = TODAY.AddDays((int)member.Id % 7 + 1) }, Ct);
    }

    [Fact]
    public async Task Only_those_who_lead_or_dispatch_its_team_those_above_and_admins_delete_it_until_it_has_a_Requester()
    {
        long task = await ReceiveAsync();
        await Cast.Dina.AssignAsync(task, Cast.Mona.Id);
        foreach (TestWorkspace.Member member in new[] { Cast.Mona, Cast.Omar })
        {
            Assert.False((await member.Tasks.GetTaskAsync(task, Ct)).CanDelete);
            await TestWorkspace.AssertRefusedAsync(Refusal.TaskDeleteNotAllowed, () => Deletion(member).DeleteTaskAsync(task, Ct));
        }

        foreach (TestWorkspace.Member member in new[] { Cast.Sami, Cast.Dina, Cast.Lina, Cast.Workspace.Admin })
            await Deletion(member).DeleteTaskAsync(await ReceiveAsync(), Ct);

        long unassigned = await ReceiveAsync(FormTarget.NOBODY);
        await TestWorkspace.AssertRefusedAsync(Refusal.TaskDeleteNotAllowed, () => Deletion(Cast.Mona).DeleteTaskAsync(unassigned, Ct));
        await Deletion(Cast.Dina).DeleteTaskAsync(unassigned, Ct);

        await Cast.Mona.HandOffAsync(task, Cast.StudioId);
        await TestWorkspace.AssertRefusedAsync(Refusal.TaskDeleteNotAllowed, () => Deletion(Cast.Dina).DeleteTaskAsync(task, Ct));
        await Deletion(Cast.Mona).DeleteTaskAsync(task, Ct);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_next_copy_of_a_Repeat_has_neither_the_mark_nor_a_Requester(bool hasRequester)
    {
        long task = await ReceiveAsync();
        TestWorkspace.Member assignee = Cast.Mona;
        if (hasRequester)
        {
            await ForwardToStudioAsync(task);
            assignee = Cast.Lina;
        }

        await Cast.Lina.AssignAsync(task, assignee.Id);
        await Cast.Lina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, TODAY.AddDays(1)), Ct);
        await Cast.Lina.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = task, Kind = RepeatKind.WorkingDays }, Ct);
        await assignee.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);

        TaskDetail copy = await ReadAsync((await TaskIdsAsync()).Single(id => id != task));
        Assert.Equal((false, null), (copy.IsOutside, copy.Requester?.Name));
        Assert.Equal(hasRequester, (await ReadAsync(task)).Requester is not null);
    }

    [Theory]
    [InlineData(InboxQueue.TeamIntake)]
    [InlineData(InboxQueue.Activity)]
    public async Task Requests_from_outside_are_one_row_for_each_form_and_day(InboxQueue queue)
    {
        FormTarget target = queue == InboxQueue.TeamIntake ? FormTarget.OWN_INTAKE : FormTarget.NOBODY;
        long banner = await OpenToAnyoneAsync(content => content.Target = target);
        long poster = await OpenToAnyoneAsync(content => (content.Name, content.Target) = ("Poster request", target));
        for (int count = 0; count < 3; count++)
            await SendAsync(banner);

        for (int count = 0; count < 2; count++)
            await SendAsync(poster);

        await Cast.Workspace.Server.Api<Application.Forms.IPublicFormService>(Cast.Omar.Browser).SendPublicFormAsync(await FillAsync(await Forms.KeyAsync(banner)), Ct);

        IReadOnlyList<InboxItemView> items = await Cast.Workspace.Server.Api<IInboxService>(Cast.Dina.Browser).GetItemsAsync(queue, Ct);

        Assert.Equal(6, items.Count);
        Assert.Equal([("2 requests from outside through \u2068Poster request\u2069", 2, "Poster request"), ("3 requests from outside through \u2068Banner request\u2069", 3, "Banner request")],
            items.Select(item => item.Group).OfType<InboxGroupView>().Distinct().Select(group => (group.Text, group.Count, group.Subject!)).Order());

        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        await SendAsync(banner);
        Assert.Single(await Cast.Workspace.Server.Api<IInboxService>(Cast.Dina.Browser).GetItemsAsync(queue, Ct), item => item.Group is null && item.Actor.Kind == Domain.People.ActorKind.Outside);
    }

    [Fact]
    public async Task Arrivals_stay_in_the_Inbox_grouped_once_their_form_is_gone()
    {
        long form = await OpenToAnyoneAsync();
        await SendAsync(form);
        await SendAsync(form);
        await Forms.Of(Cast.Dina).DeleteFormAsync(form, Ct);
        await AssertGroupedAsync();

        await Deletion(Cast.Workspace.Admin).PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Form, Id = form }, Ct);
        await AssertGroupedAsync();

        async Task AssertGroupedAsync()
        {
            IReadOnlyList<InboxItemView> items = await Cast.Workspace.Server.Api<IInboxService>(Cast.Dina.Browser).GetItemsAsync(InboxQueue.TeamIntake, Ct);
            InboxGroupView group = Assert.Single(items.Select(item => item.Group).Distinct())!;
            Assert.Equal((2, "Outside sent 2 tasks to \u2068Art\u2069's Intake", null), (group.Count, group.Text, group.Subject));
        }
    }

    private protected override Task<ArtTeamCast> StartCastAsync() => ArtTeamCast.StartAsync(Postgres, TODAY);

    /// <summary>Has Nada send a new Public form to <paramref name="target" />, the team's own Intake when it is null, and answers the task it made.</summary>
    private async Task<long> ReceiveAsync(FormTarget? target = null)
    {
        await SendAsync(await OpenToAnyoneAsync(content => content.Target = target ?? FormTarget.OWN_INTAKE));
        return (await TaskIdsAsync()).Max();
    }

    private IIntakeService Intake(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IIntakeService>(member.Browser);

    private IDeletionService Deletion(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IDeletionService>(member.Browser);

    private Task ForwardToStudioAsync(long task) => Intake(Cast.Dina).ForwardAsync(new SendToTeamForm { TaskId = task, TeamId = Cast.StudioId }, Ct);

    private async Task<IReadOnlyList<IntakeRow>> RowsAsync(TestWorkspace.Member member, long team) =>
        (await Intake(member).GetIntakeAsync(new IntakeQuery { TeamId = team }, Ct)).Single(group => group.TeamId == team).Tasks;

    private Task<TaskDetail> ReadAsync(long task) => Cast.Dina.Tasks.GetTaskAsync(task, Ct);

    private async Task<int> CountNoticesAsync()
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        return await db.InboxItems.CountAsync(Ct);
    }
}
