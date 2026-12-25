using System.Text.Json.Nodes;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>Due dates of many tasks Huda requested, moved by Mona, that push sends as one message for each change.</summary>
public sealed class PushDueDateMessageTests(PostgresContainer postgres) : PushTestsBase(postgres)
{
    private static readonly DateOnly MONDAY = new(2026, 12, 14);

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

    /// <summary>Has Huda ask Art for <paramref name="count" /> tasks, which its lead assigns to Mona.</summary>
    private async Task<List<long>> RequestAsync(int count)
    {
        TestWorkspace.Member lead = await Workspace.AddPersonToAsync("Lina Farouk", (ArtId, TeamRole.Lead));
        List<long> tasks = [];
        for (int task = 0; task < count; task++)
        {
            tasks.Add(await Huda.QuickAddAsync(ProjectId, $"Poster {task}"));
            await Huda.AssignTeamAsync(tasks[^1], ArtId);
            await lead.AssignAsync(tasks[^1], Mona.Id);
        }

        return tasks;
    }

    private Task<SelectionDatesResult> MoveAsync(List<long> taskIds, DateOnly due) =>
        Workspace.Server.Api<ISelectionService>(Mona.Browser).ChangeDatesAsync(new SelectionDatesForm { TaskIds = taskIds, Due = new DateUpdate(due) }, Ct);
}
