using System.Text.Json.Nodes;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.Projects;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>Due dates of many tasks Huda requested, moved by Mona, that push sends as one message for each change.</summary>
public sealed class PushDueDateMessageTests(PostgresContainer postgres) : PushTestsBase(postgres)
{
    private static readonly DateOnly MONDAY = new(2026, 12, 14);
    private static readonly DateOnly REQUESTED = new(2027, 3, 1);

    [Theory]
    [InlineData("en", "Mona Al-Saud changed the Due date on 3 tasks")]
    [InlineData("ar", "غُيّر تاريخ الاستحقاق في 3 مهام بواسطة Mona Al-Saud")]
    public async Task Due_dates_one_change_moved_keep_a_row_each_and_go_as_one_message_that_names_no_task(string language, string sentence)
    {
        await Workspace.Server.Api<IPersonLanguageService>(Huda.Browser).SaveAsync(Language.Find(language)!, Ct);
        List<long> tasks = await RequestAsync(3);
        await MoveAsync(tasks, MONDAY);

        await PassAsync(MINUTE);
        await PassAsync(MINUTE);

        IReadOnlyList<InboxItemView> rows = await HudaInbox.GetItemsAsync(InboxQueue.WaitingOnOthers, Ct);
        Assert.Equal((3, true), (rows.Count, rows.All(row => row is { Group: null, IsNew: true })));
        JsonObject message = Assert.Single(Service.MessagesOf(Phone));
        Assert.Equal((sentence, string.Empty, "/inbox?view=all"), (Plain(Of(message, "title")), Of(message, "body"), Of(message, "url")));
    }

    [Fact]
    public async Task One_reason_for_moving_every_Due_date_is_added_once_to_its_own_change_only()
    {
        List<long> tasks = await RequestAsync(2);
        await MoveAsync(tasks, (MONDAY, "Client asked"));
        Workspace.Server.Clock.Advance(SECOND);
        await MoveAsync(tasks, MONDAY.AddDays(1));

        await PassAsync(MINUTE);

        Assert.Equal([string.Empty, "Client asked"], Service.MessagesOf(Phone).Select(message => Of(message, "body")).Order());
        Assert.All(Service.MessagesOf(Phone), message => Assert.Equal("Mona Al-Saud changed the Due date on 2 tasks", Plain(Of(message, "title"))));
    }

    [Fact]
    public async Task A_reason_not_every_task_carries_is_left_out_nor_is_an_earlier_one_or_that_of_an_undone_change_added()
    {
        List<long> tasks = await RequestAsync(2);
        await MoveAsync(tasks, (MONDAY, "Client asked"));
        await Workspace.Server.Api<IDependencyService>(Mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = tasks[1], OtherTaskId = tasks[0], Direction = DependencyDirection.BlockedBy }, Ct);
        await PassAsync(MINUTE);
        int before = Service.MessagesOf(Phone).Count;
        SelectionDatesResult moved = await MoveAsync(tasks[..1], (MONDAY.AddDays(7), "Client asked"));
        await PassAsync(MINUTE);
        await Mona.Dates.UndoDateChangeAsync(moved.UndoToken!.Value, Ct);
        await PassAsync(MINUTE);

        Assert.Equal([("Mona Al-Saud changed the Due date on 2 tasks", string.Empty), ("Mona Al-Saud put the Due date on 2 tasks back", string.Empty)],
            Service.MessagesOf(Phone).Skip(before).Select(message => (Plain(Of(message, "title")), Of(message, "body"))));
    }

    [Fact]
    public async Task One_moved_Due_date_goes_without_its_reason()
    {
        await MoveAsync(await RequestAsync(1), (MONDAY, "Client asked"));

        await PassAsync(MINUTE);

        Assert.Equal(string.Empty, Of(Assert.Single(Service.MessagesOf(Phone)), "body"));
    }

    [Theory]
    [InlineData(true, 3)]
    [InlineData(false, 2)]
    public async Task Due_dates_past_the_Requested_date_are_counted_with_the_others_of_their_change_when_their_topic_is_on(bool isOn, int count)
    {
        List<long> tasks = await RequestAsync(2);
        tasks.Add(await AddPastRequestedAsync(ProjectId));
        await Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = ArtId, PersonId = Huda.Id, Role = TeamRole.Lead }, Ct);
        await ChooseAsync(NoticeTopic.RestOfActivity, isOn);
        await MoveAsync(tasks, MONDAY);
        Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.Activity, Ct), item => item.Kind == NoticeKind.DueDatePassedRequested);

        await PassAsync(MINUTE);
        await PassAsync(MINUTE);

        Assert.Equal($"Mona Al-Saud changed the Due date on {count} tasks", Plain(Of(Assert.Single(Service.MessagesOf(Phone)), "title")));
    }

    [Fact]
    public async Task A_task_the_person_may_no_longer_read_is_not_counted()
    {
        List<long> tasks = await RequestAsync(2);
        long studio = await Workspace.CreateTeamAsync("Studio");
        await Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = studio, PersonId = Mona.Id, Role = TeamRole.Member }, Ct);
        await Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = studio, PersonId = Huda.Id, Role = TeamRole.Lead }, Ct);
        long closing = await Mona.CreateProjectAsync("Quiet work", studio);
        tasks.Add(await AddPastRequestedAsync(closing));
        await ChooseAsync(NoticeTopic.RestOfActivity, true);
        await MoveAsync(tasks, MONDAY);
        Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.Activity, Ct), item => item.Kind == NoticeKind.DueDatePassedRequested);
        await Workspace.Admin.Teams.RemoveMemberAsync(studio, Huda.Id, Ct);
        await Mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = closing, Visibility = ItemVisibility.Private }, Ct);

        await PassAsync(MINUTE);

        Assert.Equal("Mona Al-Saud changed the Due date on 2 tasks", Plain(Of(Assert.Single(Service.MessagesOf(Phone)), "title")));
    }

    [Fact]
    public async Task Two_changes_are_two_messages()
    {
        List<long> tasks = await RequestAsync(4);
        await MoveAsync(tasks[..2], MONDAY);
        await MoveAsync(tasks[2..], MONDAY);

        await PassAsync(MINUTE);

        Assert.Equal(["Mona Al-Saud changed the Due date on 2 tasks", "Mona Al-Saud changed the Due date on 2 tasks"], Service.MessagesOf(Phone).Select(message => Plain(Of(message, "title"))));
    }

    [Fact]
    public async Task One_task_left_unseen_goes_as_an_ordinary_message()
    {
        await MoveAsync(await RequestAsync(2), MONDAY);
        IReadOnlyList<InboxItemView> rows = await HudaInbox.GetItemsAsync(InboxQueue.WaitingOnOthers, Ct);
        await HudaInbox.MarkSeenAsync(rows[0].Id, Ct);

        await PassAsync(MINUTE);

        JsonObject message = Assert.Single(Service.MessagesOf(Phone));
        Assert.Equal((rows[1].Text, $"/inbox?view=all&item={rows[1].Id}"), (Of(message, "title"), Of(message, "url")));
    }

    [Fact]
    public async Task Dates_put_back_are_a_message_of_their_own()
    {
        List<long> tasks = await RequestAsync(2);
        SelectionDatesResult moved = await MoveAsync(tasks, MONDAY);
        await PassAsync(SECOND);
        await Mona.Dates.UndoDateChangeAsync(moved.UndoToken!.Value, Ct);

        await PassAsync(MINUTE);

        Assert.Equal(["Mona Al-Saud changed the Due date on 2 tasks", "Mona Al-Saud put the Due date on 2 tasks back"], Service.MessagesOf(Phone).Select(message => Plain(Of(message, "title"))).Order());
    }

    [Fact]
    public async Task Notices_held_for_an_Undo_offer_go_as_one_message_a_minute_after_it_closes()
    {
        SelectionDatesResult moved = await Workspace.Server.Api<ISelectionService>(Mona.Browser)
            .ChangeDatesAsync(new SelectionDatesForm { TaskIds = await RequestAsync(2), Due = new DateUpdate(MONDAY), IsNoticeHeld = true }, Ct);
        await PassAsync(MINUTE);
        Assert.Empty(Service.MessagesOf(Phone));
        await Mona.Dates.CloseDateChangeAsync(moved.UndoToken!.Value, Ct);

        await PassAsync(MINUTE - SECOND);
        Assert.Empty(Service.MessagesOf(Phone));
        await PassAsync(SECOND);

        Assert.Equal("Mona Al-Saud changed the Due date on 2 tasks", Plain(Of(Assert.Single(Service.MessagesOf(Phone)), "title")));
    }

    /// <summary>Has Huda ask Art for <paramref name="count" /> tasks by a day after every other in these tests, which its lead assigns to Mona, and archive what she is told of that.</summary>
    private async Task<List<long>> RequestAsync(int count)
    {
        TestWorkspace.Member lead = await Workspace.AddPersonToAsync("Lina Farouk", (ArtId, TeamRole.Lead));
        List<long> tasks = [];
        for (int task = 0; task < count; task++)
        {
            tasks.Add(await Huda.QuickAddAsync(ProjectId, $"Poster {task}"));
            await Huda.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = tasks[^1], Date = REQUESTED }, Ct);
            await Huda.AssignTeamAsync(tasks[^1], ArtId);
            await lead.AssignAsync(tasks[^1], Mona.Id);
        }

        foreach (InboxItemView told in await HudaInbox.GetItemsAsync(InboxQueue.WaitingOnOthers, Ct))
            await HudaInbox.ArchiveAsync(told.Id);

        return tasks;
    }

    /// <summary>A task of Mona's own in the project, whose Requested date is before Monday.</summary>
    private async Task<long> AddPastRequestedAsync(long projectId)
    {
        long task = await Mona.QuickAddAsync(projectId, "Ink the hero");
        await Mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = task, Date = MONDAY.AddDays(-4) }, Ct);
        await Mona.AssignAsync(task, Mona.Id);
        return task;
    }

    private Task<SelectionDatesResult> MoveAsync(List<long> taskIds, DateOnly due) => MoveAsync(taskIds, (due, string.Empty));

    private Task<SelectionDatesResult> MoveAsync(List<long> taskIds, (DateOnly Due, string Reason) move) =>
        Workspace.Server.Api<ISelectionService>(Mona.Browser).ChangeDatesAsync(new SelectionDatesForm { TaskIds = taskIds, Due = new DateUpdate(move.Due), ReasonText = move.Reason }, Ct);
}
