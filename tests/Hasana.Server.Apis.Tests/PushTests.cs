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
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Agents;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Push;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

public sealed class PushTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TimeSpan MINUTE = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan SECOND = TimeSpan.FromSeconds(1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakePushDevice _phone = new();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private long _art;
    private long _project;
    private long _task;

    private IInboxService HudaInbox => _workspace.Server.Api<IInboxService>(_huda.Browser);

    private ICommentService MonaComments => _workspace.Server.Api<ICommentService>(_mona.Browser);

    private FakePushService Service => _workspace.Server.Push;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await PushOf(_huda).TurnOnAsync(_phone.Form, Ct);
    }

    public async ValueTask DisposeAsync()
    {
        _phone.Dispose();
        await _workspace.DisposeAsync();
    }

    [Theory]
    [InlineData("en", "ltr")]
    [InlineData("ar", "rtl")]
    public async Task A_notice_goes_out_once_after_a_minute_as_the_sentence_of_its_Inbox_row_in_the_persons_language(string language, string direction)
    {
        await _workspace.Server.Api<IPersonLanguageService>(_huda.Browser).SaveAsync(Language.Find(language)!, Ct);
        await _mona.AssignAsync(_task, _huda.Id);
        InboxItemView item = Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct));

        await PassAsync(MINUTE - SECOND);
        Assert.Empty(Service.MessagesOf(_phone));
        await PassAsync(SECOND);
        await PassAsync(MINUTE);

        JsonObject message = Assert.Single(Service.MessagesOf(_phone));
        Assert.Equal((item.Text, string.Empty, $"/inbox?view=all&item={item.Id}", language, direction), (Of(message, "title"), Of(message, "body"), Of(message, "url"), Of(message, "lang"), Of(message, "dir")));
        Assert.Equal((await PushOf(_huda).GetAsync(Ct)).PublicKey, Assert.Single(Service.Signers).Key);
    }

    [Fact]
    public async Task A_message_carries_the_start_of_the_comment_as_it_reads_when_it_is_sent()
    {
        long comment = await MentionHudaAsync("one");
        await using (HasanaDbContext db = _workspace.OpenDatabase())
        {
            string edited = $"**Ask** [@x](hasana:person/{_huda.Id}) {new string('b', 400)}";
            await db.Comments.Where(written => written.Id == comment).ExecuteUpdateAsync(set => set.SetProperty(written => written.Body, edited), Ct);
        }

        await PassAsync(MINUTE);

        string body = Of(Assert.Single(Service.MessagesOf(_phone)), "body");
        Assert.StartsWith("Ask @Huda Karim bbb", body.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.InRange(body.Length, 140, 150);
    }

    [Fact]
    public async Task A_message_carries_a_verdicts_note_and_a_decisions_question()
    {
        await _huda.AssignAsync(_task, _huda.Id);
        await _huda.RequestApprovalAsync(_task, _mona);
        await _mona.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = await _mona.FirstDeliverableIdAsync(_task), Round = 1, Verdict = Verdict.RequestChanges, Comment = "Make the sky darker" }, Ct);
        await PassAsync(MINUTE);
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _task, Question = "Which blue?", DeciderId = _huda.Id }, Ct);
        await PassAsync(MINUTE);

        Assert.Equal(["Make the sky darker", "Which blue?"], Service.MessagesOf(_phone).Select(message => Of(message, "body")));
    }

    [Fact]
    public async Task The_name_of_a_private_task_shows_to_whoever_may_read_it()
    {
        long secret = await _mona.CreateProjectAsync("Quiet work", (_art, ItemVisibility.Private));
        await _mona.AssignAsync(await _mona.QuickAddAsync(secret, "Plan the surprise"), _huda.Id);

        await PassAsync(MINUTE);

        Assert.Contains("Plan the surprise", Of(Assert.Single(Service.MessagesOf(_phone)), "title"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("seen")]
    [InlineData("archived")]
    [InlineData("snoozed")]
    public async Task An_item_dealt_with_within_the_minute_sends_nothing_nor_does_a_returning_snooze(string dealt)
    {
        await _mona.AssignAsync(_task, _huda.Id);
        long item = Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.AssignedToMe, Ct)).Id;
        await (dealt switch
        {
            "seen" => HudaInbox.MarkSeenAsync(item, Ct),
            "archived" => HudaInbox.ArchiveAsync(item, Ct),
            _ => HudaInbox.SnoozeAsync(new SnoozeInboxItemForm { ItemId = item, Period = SnoozePeriod.ThreeHours }, Ct),
        });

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
            await _mona.AssignAsync(_task, _mona.Id);
            await _mona.RequestApprovalAsync(_task, _huda);
            Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.ReviewsForMe, Ct));
            await _mona.Reviews.CancelRequestAsync(_task, Ct);
        }
        else
        {
            await _mona.AssignAsync(_task, _huda.Id);
            await _mona.AssignAsync(_task, _mona.Id);
        }

        await PassAsync(MINUTE);

        Assert.Equal(0, Service.Asked);
    }

    [Fact]
    public async Task An_Intake_item_triaged_within_the_minute_sends_nothing()
    {
        long studio = await _workspace.CreateTeamAsync("Studio");
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = studio, PersonId = _huda.Id, Role = TeamRole.Lead }, Ct);
        await _mona.AssignTeamAsync(_task, studio);
        Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.TeamIntake, Ct));
        await _huda.AssignAsync(_task, _huda.Id);

        await PassAsync(MINUTE);

        Assert.Equal(0, Service.Asked);
    }

    [Theory]
    [InlineData(null, PushSender.PROJECT_CONTACT)]
    [InlineData("http://localhost:8080", PushSender.PROJECT_CONTACT)]
    [InlineData("https://hasana.alnoor.example/", "https://hasana.alnoor.example")]
    public async Task A_message_names_the_address_set_when_it_is_sent_else_the_projects_page(string? address, string contact)
    {
        await _mona.AssignAsync(_task, _huda.Id);
        IConfiguration configuration = _workspace.Server.Services.GetRequiredService<IConfiguration>();
        string? before = configuration[ConfiguredAddress.PUBLIC_URL_KEY];
        try
        {
            configuration[ConfiguredAddress.PUBLIC_URL_KEY] = address;
            await PassAsync(MINUTE);
        }
        finally
        {
            configuration[ConfiguredAddress.PUBLIC_URL_KEY] = before;
        }

        Assert.Equal(contact, Assert.Single(Service.Signers).Contact);
    }

    [Fact]
    public async Task A_notice_held_for_an_Undo_offer_starts_its_minute_when_the_offer_closes_and_an_undone_one_sends_nothing()
    {
        AssignmentChangeResult undone = await AssignHeldAsync();
        await _mona.Undo.UndoAsync(undone.UndoToken!.Value, Ct);
        await PassAsync(TimeSpan.FromMinutes(10));
        AssignmentChangeResult kept = await AssignHeldAsync();
        await PassAsync(3 * MINUTE);
        await _mona.Undo.CloseAsync(kept.UndoToken!.Value, Ct);

        await PassAsync(MINUTE - SECOND);
        Assert.Equal(0, Service.Asked);
        await PassAsync(SECOND);

        Assert.Single(Service.MessagesOf(_phone));
    }

    [Fact]
    public async Task A_task_no_longer_readable_a_deleted_comment_and_a_deactivated_person_send_nothing()
    {
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member omar = await _workspace.AddPersonToAsync("Omar Salem", (engineering, TeamRole.Member));
        long bridge = await omar.CreateProjectAsync("Bridge", engineering);
        long task = await omar.QuickAddAsync(bridge, "Weld the frame");
        await _workspace.Server.Api<ICommentService>(omar.Browser).AddCommentAsync(new NewCommentForm { TaskId = task, Body = $"[@x](hasana:person/{_huda.Id})" }, Ct);
        await _huda.Followers.UnfollowTaskAsync(task, Ct);
        await omar.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = bridge, Visibility = ItemVisibility.Private }, Ct);
        await PassAsync(MINUTE);
        await MonaComments.DeleteCommentAsync(await MentionHudaAsync("two"), Ct);
        await PassAsync(MINUTE);
        await _mona.AssignAsync(_task, _huda.Id);
        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_huda.Id, Ct);
        await PassAsync(MINUTE);

        Assert.Equal(0, Service.Asked);
    }

    [Fact]
    public async Task A_mention_in_a_comment_on_a_Status_update_carries_the_comment_until_it_is_deleted()
    {
        IStatusUpdateCommentService comments = _workspace.Server.Api<IStatusUpdateCommentService>(_mona.Browser);
        long update = await _workspace.Server.Api<IStatusUpdateService>(_mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = _project, Value = StatusUpdateValue.OnTrack, Title = "Week one" }, Ct);
        await comments.AddCommentAsync(new NewStatusUpdateCommentForm { StatusUpdateId = update, Body = $"Well done [@x](hasana:person/{_huda.Id})" }, Ct);
        await PassAsync(MINUTE);
        await comments.DeleteCommentAsync(await comments.AddCommentAsync(new NewStatusUpdateCommentForm { StatusUpdateId = update, Body = $"Never mind [@x](hasana:person/{_huda.Id})" }, Ct), Ct);
        await PassAsync(MINUTE);

        Assert.StartsWith("Well done", Of(Assert.Single(Service.MessagesOf(_phone)), "body"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_is_only_Activity_stays_in_the_Inbox()
    {
        await _mona.Projects.SetOwnerAsync(new ProjectOwnerForm { ProjectId = _project, PersonId = _huda.Id }, Ct);
        Assert.Single(await HudaInbox.GetItemsAsync(InboxQueue.Activity, Ct));

        await PassAsync(MINUTE);

        Assert.Equal(0, Service.Asked);
    }

    [Fact]
    public async Task Trouble_is_tried_again_for_up_to_an_hour_with_growing_pauses()
    {
        Service.Refusal = HttpStatusCode.ServiceUnavailable;
        await _mona.AssignAsync(_task, _huda.Id);
        await PassAsync(MINUTE);
        await PassAsync(MINUTE);
        await PassAsync(MINUTE);
        Assert.Equal(2, Service.Asked);
        Service.Refusal = null;
        await PassAsync(MINUTE);
        Assert.Single(Service.MessagesOf(_phone));

        Service.Refusal = HttpStatusCode.ServiceUnavailable;
        await MentionHudaAsync("one");
        for (int minute = 0; minute < 62; minute++)
            await PassAsync(MINUTE);

        Service.Refusal = null;
        int asked = Service.Asked;
        await PassAsync(TimeSpan.FromHours(1));

        Assert.Equal(asked, Service.Asked);
        Assert.Single(Service.MessagesOf(_phone));
    }

    [Fact]
    public async Task The_pause_a_push_service_asks_for_holds_every_message_to_the_device()
    {
        Service.Refusal = HttpStatusCode.TooManyRequests;
        Service.RetryAfter = TimeSpan.FromMinutes(20);
        await _mona.AssignAsync(_task, _huda.Id);
        await MentionHudaAsync("one", await _mona.QuickAddAsync(_project, "Ink the hero"));
        await PassAsync(MINUTE);
        Service.Refusal = null;
        int asked = Service.Asked;

        await PassAsync(TimeSpan.FromMinutes(19));
        Assert.Equal(asked, Service.Asked);
        await PassAsync(MINUTE);

        Assert.Equal(2, Service.MessagesOf(_phone).Count);
    }

    [Fact]
    public async Task A_pause_past_the_hour_drops_the_message_and_holds_the_devices_others()
    {
        await _mona.AssignAsync(_task, _huda.Id);
        await PassAsync(TimeSpan.FromSeconds(30));
        await MentionHudaAsync("later", await _mona.QuickAddAsync(_project, "Ink the hero"));
        Service.Refusal = HttpStatusCode.TooManyRequests;
        Service.RetryAfter = TimeSpan.FromHours(2);
        await PassAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(1, Service.Asked);
        Service.Refusal = null;

        await PassAsync(TimeSpan.FromHours(2) - SECOND);
        Assert.Equal(1, Service.Asked);
        await PassAsync(SECOND);

        Assert.StartsWith("later", Of(Assert.Single(Service.MessagesOf(_phone)), "body"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task A_message_dropped_after_an_hour_of_trouble_is_logged_with_the_reason(HttpStatusCode status)
    {
        Service.Refusal = status;
        await _mona.AssignAsync(_task, _huda.Id);
        ListLogger<NoticeDeliveries> logger = new();
        for (int minute = 0; minute < 65; minute++)
        {
            _workspace.Server.Clock.Advance(MINUTE);
            await using AsyncServiceScope scope = _workspace.Server.Services.CreateAsyncScope();
            NoticeDeliveries deliveries = ActivatorUtilities.CreateInstance<NoticeDeliveries>(scope.ServiceProvider, _workspace.Server.Clock, logger);
            foreach (long delivery in await deliveries.ReadDueAsync(Ct))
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
        await _mona.AssignAsync(_task, _huda.Id);
        _workspace.Server.Clock.Advance(MINUTE);
        Task sending = _workspace.Server.SendDueNoticesAsync();
        while (Service.Asked == 0)
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, Ct);

        await _mona.RenameAsync(_task, "Sketch the villain");
        _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(10));
        await sending;
        Service.IsSilent = false;
        await PassAsync(MINUTE);

        Assert.Contains("Sketch the villain", Of(Assert.Single(Service.MessagesOf(_phone)), "title"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.Gone)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task A_device_its_service_no_longer_knows_gets_nothing_until_Hasana_is_opened_there(HttpStatusCode status)
    {
        Service.Refusal = status;
        await _mona.AssignAsync(_task, _huda.Id);
        await PassAsync(MINUTE);
        PushSetup dropped = await PushOf(_huda).GetAsync(Ct);
        Service.Refusal = null;

        await MentionHudaAsync("missed", await _mona.QuickAddAsync(_project, "Ink the hero"));
        await PassAsync(MINUTE);
        Assert.Equal(1, Service.Asked);
        _phone.Address += "-renewed";
        Assert.True(await PushOf(_huda).RenewAsync(_phone.Form, Ct));
        await MentionHudaAsync("one");
        await PassAsync(MINUTE);

        Assert.True(dropped.IsOnHere);
        Assert.True(Assert.Single(dropped.Devices).IsExpired);
        Assert.False(Assert.Single((await PushOf(_huda).GetAsync(Ct)).Devices).IsExpired);
        Assert.Single(Service.MessagesOf(_phone));
    }

    private static string Of(JsonObject message, string part) => message[part]!.GetValue<string>();

    private IPushDeviceService PushOf(TestWorkspace.Member member) => _workspace.Server.Api<IPushDeviceService>(member.Browser);

    private Task<long> MentionHudaAsync(string words, long? taskId = null) =>
        MonaComments.AddCommentAsync(new NewCommentForm { TaskId = taskId ?? _task, Body = $"{words} [@x](hasana:person/{_huda.Id})" }, Ct);

    private Task<AssignmentChangeResult> AssignHeldAsync() => _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _task, PersonId = _huda.Id, IsNoticeHeld = true }, Ct);

    /// <summary>Lets <paramref name="time" /> go by and sends what is due then.</summary>
    private async Task PassAsync(TimeSpan time)
    {
        _workspace.Server.Clock.Advance(time);
        await _workspace.Server.SendDueNoticesAsync();
    }
}
