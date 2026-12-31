using System.Net;
using System.Text.Json.Nodes;
using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.People;
using Hasana.Application.Decisions;
using Hasana.Application.Projects;
using Hasana.Application.Push;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Projects;
using Hasana.Domain.Push;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

public sealed class PushTests(PostgresContainer postgres) : PushTestsBase(postgres)
{
    /// <summary>How many messages the worker sends at once.</summary>
    private const int SENT_AT_ONCE = 16;

    [Theory]
    [InlineData("en", "ltr")]
    [InlineData("ar", "rtl")]
    public async Task A_notice_goes_out_once_after_a_minute_as_the_sentence_of_its_Inbox_row_in_the_persons_language(string language, string direction)
    {
        await Workspace.Server.Api<IPersonLanguageService>(Huda.Browser).SaveAsync(Language.Find(language)!, Ct);
        await Mona.AssignAsync(TaskId, Huda.Id);
        InboxItemView item = Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));

        await PassAsync(MINUTE - SECOND);
        Assert.Empty(Service.MessagesOf(Phone));
        await PassAsync(SECOND);
        await PassAsync(MINUTE);

        JsonObject message = Assert.Single(Service.MessagesOf(Phone));
        Assert.Equal((item.Text, string.Empty, $"/inbox?view=all&item={item.Id}", language, direction), (Of(message, "title"), Of(message, "body"), Of(message, "url"), Of(message, "lang"), Of(message, "dir")));
        Assert.Equal((await PushOf(Huda).GetAsync(Ct)).PublicKey, Assert.Single(Service.Signers).Key);
    }

    [Theory]
    [InlineData("Sketch", "Sketch: Out of office")]
    [InlineData("", "Out of office")]
    public async Task A_declined_review_goes_with_its_deliverable_and_the_reason(string deliverable, string body)
    {
        await ChooseAsync(NoticeTopic.RestOfActivity, true);
        await Huda.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = TaskId, Deliverables = [new DeliverableForm { Name = deliverable, ReviewerIds = [Mona.Id] }] }, Ct);

        await Mona.Reviews.DeclineAsync(new DeclineReviewForm { TaskId = TaskId, DeliverableId = await Mona.FirstDeliverableIdAsync(TaskId), Comment = "Out of office" }, Ct);
        await PassAsync(MINUTE);

        Assert.Equal(body, Plain(Of(Assert.Single(Service.MessagesOf(Phone)), "body")));
    }

    [Theory]
    [InlineData("en", "Link 2: Out of office")]
    [InlineData("ar", "رابط 2: Out of office")]
    public async Task A_declined_review_of_one_of_several_without_a_name_goes_with_what_heads_it(string language, string body)
    {
        await ChooseAsync(NoticeTopic.RestOfActivity, true);
        await Workspace.Server.Api<IPersonLanguageService>(Huda.Browser).SaveAsync(Language.Find(language)!, Ct);
        long kind = (await Huda.Reviews.GetRequestOptionsAsync(TaskId, Ct)).Kinds.First(offered => offered.Carries == DeliverableCarries.Link).Id;
        DeliverableForm[] links = [.. Enumerable.Range(1, 2).Select(number => new DeliverableForm { KindId = kind, Link = $"https://drive.example/{number}", ReviewerIds = [Mona.Id] })];
        await Huda.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = TaskId, Deliverables = [.. links] }, Ct);
        long second = (await Huda.Tasks.GetTaskAsync(TaskId, Ct)).Review!.Deliverables[1].Id;

        await Mona.Reviews.DeclineAsync(new DeclineReviewForm { TaskId = TaskId, DeliverableId = second, Comment = "Out of office" }, Ct);
        await PassAsync(MINUTE);

        Assert.Equal(body, Plain(Of(Assert.Single(Service.MessagesOf(Phone)), "body")));
    }

    [Fact]
    public async Task A_returned_task_goes_with_the_note_it_came_back_with()
    {
        await Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = ArtId, PersonId = Huda.Id, Role = TeamRole.Lead }, Ct);
        await Mona.AssignAsync(TaskId, Mona.Id);

        await Mona.ReturnAsync(TaskId, "Needs a brief");
        await PassAsync(MINUTE);

        JsonObject message = Assert.Single(Service.MessagesOf(Phone));
        InboxItemView told = Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.TeamIntake, Ct));
        Assert.Equal((NoticeKind.ReturnedToIntake, told.Text, "Needs a brief"), (told.Kind, Of(message, "title"), Of(message, "body")));
    }

    [Fact]
    public async Task A_message_carries_the_start_of_the_comment_as_it_reads_when_it_is_sent()
    {
        long comment = await MentionHudaAsync("one");
        await using (HasanaDbContext db = Workspace.OpenDatabase())
        {
            string edited = $"**Ask** [@x](hasana:person/{Huda.Id}) {new string('b', 400)}";
            await db.Comments.Where(written => written.Id == comment).ExecuteUpdateAsync(set => set.SetProperty(written => written.Body, edited), Ct);
        }

        await PassAsync(MINUTE);

        string body = Of(Assert.Single(Service.MessagesOf(Phone)), "body");
        Assert.StartsWith("Ask @Huda Karim bbb", Plain(body), StringComparison.Ordinal);
        Assert.InRange(body.Length, 140, 150);
    }

    [Fact]
    public async Task A_message_carries_a_verdicts_note_and_a_decisions_question()
    {
        await Huda.AssignAsync(TaskId, Huda.Id);
        await Huda.RequestApprovalAsync(TaskId, Mona);
        await Mona.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = TaskId, DeliverableId = await Mona.FirstDeliverableIdAsync(TaskId), Round = 1, Verdict = Verdict.RequestChanges, Comment = "Make the sky darker" }, Ct);
        await PassAsync(MINUTE);
        await Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = TaskId, Question = "Which blue?", DeciderId = Huda.Id }, Ct);
        await PassAsync(MINUTE);

        Assert.Equal(["Make the sky darker", "Which blue?"], Service.MessagesOf(Phone).Select(message => Of(message, "body")));
    }

    [Fact]
    public async Task The_name_of_a_private_task_shows_to_whoever_may_read_it()
    {
        long secret = await Mona.CreateProjectAsync("Quiet work", (ArtId, ItemVisibility.Private));
        await Mona.AssignAsync(await Mona.QuickAddAsync(secret, "Plan the surprise"), Huda.Id);

        await PassAsync(MINUTE);

        Assert.Contains("Plan the surprise", Of(Assert.Single(Service.MessagesOf(Phone)), "title"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("seen")]
    [InlineData("archived")]
    [InlineData("snoozed")]
    public async Task An_item_dealt_with_within_the_minute_sends_nothing_nor_does_a_returning_snooze(string dealt)
    {
        await Mona.AssignAsync(TaskId, Huda.Id);
        long item = Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct)).Id;
        await DealWithAsync(item, dealt);

        await PassAsync(MINUTE);
        await PassAsync(TimeSpan.FromHours(3));
        await PassAsync(MINUTE);

        Assert.Equal(0, Service.Asked);
    }

    [Theory]
    [InlineData("reassigned")]
    [InlineData("review withdrawn")]
    public async Task A_request_that_no_longer_waits_after_the_minute_sends_nothing(string settled)
    {
        if (settled == "review withdrawn")
        {
            await Mona.AssignAsync(TaskId, Mona.Id);
            await Mona.RequestApprovalAsync(TaskId, Huda);
            Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
            await Mona.Reviews.CancelRequestAsync(TaskId, Ct);
        }
        else
        {
            await Mona.AssignAsync(TaskId, Huda.Id);
            await Mona.AssignAsync(TaskId, Mona.Id);
        }

        await PassAsync(MINUTE);

        Assert.Equal(0, Service.Asked);
    }

    [Fact]
    public async Task An_Intake_item_triaged_within_the_minute_sends_nothing()
    {
        long studio = await Workspace.CreateTeamAsync("Studio");
        await Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = studio, PersonId = Huda.Id, Role = TeamRole.Lead }, Ct);
        await Mona.AssignTeamAsync(TaskId, studio);
        Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.TeamIntake, Ct));
        await Huda.AcceptAsync(TaskId, Huda.Id);

        await PassAsync(MINUTE);

        Assert.Equal(0, Service.Asked);
    }

    [Theory]
    [InlineData("http://localhost:8080", null)]
    [InlineData("https://hasana.alnoor.example/", "https://hasana.alnoor.example")]
    public async Task A_message_names_the_address_set_when_it_is_sent_and_none_goes_out_without_an_https_one(string address, string? contact)
    {
        await Mona.AssignAsync(TaskId, Huda.Id);

        await AtAddressAsync(address, () => PassAsync(MINUTE));

        Assert.Equal(contact, Service.Signers.Select(signer => signer.Contact).SingleOrDefault());
    }

    [Fact]
    public async Task A_notice_held_for_an_Undo_offer_starts_its_minute_when_the_offer_closes_and_an_undone_one_sends_nothing()
    {
        AssignmentChangeResult undone = await AssignHeldAsync();
        await Mona.Undo.UndoAsync(undone.UndoToken!.Value, Ct);
        await PassAsync(TimeSpan.FromMinutes(10));
        AssignmentChangeResult kept = await AssignHeldAsync();
        await PassAsync(3 * MINUTE);
        await Mona.Undo.CloseAsync(kept.UndoToken!.Value, Ct);

        await PassAsync(MINUTE - SECOND);
        Assert.Equal(0, Service.Asked);
        await PassAsync(SECOND);

        Assert.Single(Service.MessagesOf(Phone));
    }

    [Fact]
    public async Task A_task_no_longer_readable_a_deleted_comment_and_a_deactivated_person_send_nothing()
    {
        long engineering = await Workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member omar = await Workspace.AddPersonToAsync("Omar Salem", (engineering, TeamRole.Member));
        long bridge = await omar.CreateProjectAsync("Bridge", engineering);
        long task = await omar.QuickAddAsync(bridge, "Weld the frame");
        await Workspace.Server.Api<ICommentService>(omar.Browser).AddCommentAsync(new NewCommentForm { TaskId = task, Body = $"[@x](hasana:person/{Huda.Id})" }, Ct);
        await Huda.Followers.UnfollowTaskAsync(task, Ct);
        await omar.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = bridge, Visibility = ItemVisibility.Private }, Ct);
        await PassAsync(MINUTE);
        await MonaComments.DeleteCommentAsync(await MentionHudaAsync("two"), Ct);
        await PassAsync(MINUTE);
        await Mona.AssignAsync(TaskId, Huda.Id);
        await Workspace.Server.Api<IPersonService>(Workspace.Admin.Browser).DeactivateAsync(Huda.Id, Ct);
        await PassAsync(MINUTE);

        Assert.Equal(0, Service.Asked);
    }

    [Fact]
    public async Task A_mention_in_a_comment_on_a_Status_update_carries_the_comment_until_it_is_deleted()
    {
        IStatusUpdateCommentService comments = Workspace.Server.Api<IStatusUpdateCommentService>(Mona.Browser);
        long update = await Workspace.Server.Api<IStatusUpdateService>(Mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = ProjectId, Value = StatusUpdateValue.OnTrack, Title = "Week one" }, Ct);
        await comments.AddCommentAsync(new NewStatusUpdateCommentForm { StatusUpdateId = update, Body = $"Well done [@x](hasana:person/{Huda.Id})" }, Ct);
        await PassAsync(MINUTE);
        await comments.DeleteCommentAsync(await comments.AddCommentAsync(new NewStatusUpdateCommentForm { StatusUpdateId = update, Body = $"Never mind [@x](hasana:person/{Huda.Id})" }, Ct), Ct);
        await PassAsync(MINUTE);

        Assert.StartsWith("Well done", Of(Assert.Single(Service.MessagesOf(Phone)), "body"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_is_only_Activity_stays_in_the_Inbox()
    {
        await Mona.Projects.SetOwnerAsync(new ProjectOwnerForm { ProjectId = ProjectId, PersonId = Huda.Id }, Ct);
        Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.Activity, Ct));

        await PassAsync(MINUTE);

        Assert.Equal(0, Service.Asked);
    }

    [Fact]
    public async Task Trouble_is_tried_again_for_up_to_an_hour_with_growing_pauses()
    {
        Service.Refusal = HttpStatusCode.ServiceUnavailable;
        await Mona.AssignAsync(TaskId, Huda.Id);
        await PassAsync(MINUTE);
        await PassAsync(MINUTE);
        await PassAsync(MINUTE);
        Assert.Equal(2, Service.Asked);
        Service.Refusal = null;
        await PassAsync(MINUTE);
        Assert.Single(Service.MessagesOf(Phone));

        Service.Refusal = HttpStatusCode.ServiceUnavailable;
        await MentionHudaAsync("one");
        for (int minute = 0; minute < 62; minute++)
            await PassAsync(MINUTE);

        Service.Refusal = null;
        int asked = Service.Asked;
        await PassAsync(TimeSpan.FromHours(1));

        Assert.Equal(asked, Service.Asked);
        Assert.Single(Service.MessagesOf(Phone));
    }

    [Fact]
    public async Task The_pause_a_push_service_asks_for_holds_every_message_to_the_device()
    {
        Service.Refusal = HttpStatusCode.TooManyRequests;
        Service.RetryAfter = TimeSpan.FromMinutes(20);
        await Mona.AssignAsync(TaskId, Huda.Id);
        await MentionHudaAsync("one", await Mona.QuickAddAsync(ProjectId, "Ink the hero"));
        await PassAsync(MINUTE);
        Service.Refusal = null;
        int asked = Service.Asked;

        await PassAsync(TimeSpan.FromMinutes(19));
        Assert.Equal(asked, Service.Asked);
        await PassAsync(MINUTE);

        Assert.Equal(2, Service.MessagesOf(Phone).Count);
    }

    [Fact]
    public async Task A_pause_past_the_hour_drops_the_message_and_holds_the_devices_others()
    {
        await Mona.AssignAsync(TaskId, Huda.Id);
        await PassAsync(TimeSpan.FromSeconds(30));
        await MentionHudaAsync("later", await Mona.QuickAddAsync(ProjectId, "Ink the hero"));
        Service.Refusal = HttpStatusCode.TooManyRequests;
        Service.RetryAfter = TimeSpan.FromHours(2);
        await PassAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(1, Service.Asked);
        Service.Refusal = null;

        await PassAsync(TimeSpan.FromHours(2) - SECOND);
        Assert.Equal(1, Service.Asked);
        await PassAsync(SECOND);

        Assert.StartsWith("later", Of(Assert.Single(Service.MessagesOf(Phone)), "body"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task A_message_dropped_after_an_hour_of_trouble_is_logged_with_the_reason(HttpStatusCode status)
    {
        Service.Refusal = status;
        await Mona.AssignAsync(TaskId, Huda.Id);
        ListLogger<NoticeDeliveries> logger = new();
        for (int minute = 0; minute < 65; minute++)
        {
            Workspace.Server.Clock.Advance(MINUTE);
            await using AsyncServiceScope scope = Workspace.Server.Services.CreateAsyncScope();
            NoticeDeliveries deliveries = ActivatorUtilities.CreateInstance<NoticeDeliveries>(scope.ServiceProvider, Workspace.Server.Clock, logger);
            foreach (long delivery in await deliveries.ReadDueAsync(NoticeChannel.Push, Ct))
                await deliveries.SendAsync(delivery, Ct);
        }

        string dropped = Assert.Single(logger.Messages);
        Assert.Contains("dropped", dropped, StringComparison.Ordinal);
        Assert.Contains($"status {(int)status}", dropped, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_push_service_that_never_answers_is_given_up_on_and_tried_again()
    {
        Service.IsSilent = true;
        await Mona.AssignAsync(TaskId, Huda.Id);
        Workspace.Server.Clock.Advance(MINUTE);
        Task sending = Workspace.Server.SendDueNoticesAsync();
        while (Service.Asked == 0)
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, Ct);

        await Mona.RenameAsync(TaskId, "Sketch the villain");
        Workspace.Server.Clock.Advance(TimeSpan.FromSeconds(10));
        await sending;
        Service.IsSilent = false;
        await PassAsync(MINUTE);

        Assert.Contains("Sketch the villain", Of(Assert.Single(Service.MessagesOf(Phone)), "title"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task One_persons_devices_that_never_answer_do_not_hold_up_another_persons_message()
    {
        using FakePushDevice monas = new();
        await PushOf(Mona).TurnOnAsync(monas.Form, Ct);
        for (int added = 1; added < PushDevice.MAX_PER_PERSON; added++)
        {
            using FakePushDevice device = new();
            await Workspace.Server.Api<IPushDeviceService>(Workspace.Server.CreateSessionBrowser(Huda.Id)).TurnOnAsync(device.Form, Ct);
        }

        for (int task = 0; task < 5; task++)
            await MentionHudaAsync("Look", await Mona.QuickAddAsync(ProjectId, $"Sketch {task}"));

        await Workspace.Server.Api<ICommentService>(Huda.Browser).AddCommentAsync(new NewCommentForm { TaskId = TaskId, Body = $"Done [@x](hasana:person/{Mona.Id})" }, Ct);
        Service.IsSilent = true;
        Service.AnsweredDevice = monas;
        Workspace.Server.Clock.Advance(MINUTE);

        Task sending = Workspace.Server.SendDueNoticesAsync();
        while (Service.MessagesOf(monas).Count == 0 && Service.Asked < SENT_AT_ONCE)
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, Ct);

        int toMona = Service.MessagesOf(monas).Count;
        while (!sending.IsCompleted)
        {
            Workspace.Server.Clock.Advance(TimeSpan.FromSeconds(10));
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, Ct);
        }

        await sending;
        Assert.Equal(1, toMona);
    }

    [Theory]
    [InlineData(HttpStatusCode.Gone)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task A_device_its_service_no_longer_knows_gets_nothing_until_Hasana_is_opened_there(HttpStatusCode status)
    {
        Service.Refusal = status;
        await Mona.AssignAsync(TaskId, Huda.Id);
        await PassAsync(MINUTE);
        PushSetup dropped = await PushOf(Huda).GetAsync(Ct);
        Service.Refusal = null;

        await MentionHudaAsync("missed", await Mona.QuickAddAsync(ProjectId, "Ink the hero"));
        await PassAsync(MINUTE);
        Assert.Equal(1, Service.Asked);
        Phone.Address += "-renewed";
        Assert.True(await PushOf(Huda).RenewAsync(Phone.Form, Ct));
        await MentionHudaAsync("one");
        await PassAsync(MINUTE);

        Assert.True(dropped.IsOnHere);
        Assert.True(Assert.Single(dropped.Devices).IsQuiet);
        Assert.False(Assert.Single((await PushOf(Huda).GetAsync(Ct)).Devices).IsQuiet);
        Assert.Single(Service.MessagesOf(Phone));
    }

    private Task<AssignmentChangeResult> AssignHeldAsync() => Mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = TaskId, PersonId = Huda.Id, IsNoticeHeld = true }, Ct);
}
