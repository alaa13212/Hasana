using Bunit;
using Hasana.Application.Attachments;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Attachments;
using Hasana.Domain.Reviews;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What a person does with one item of the list: hand it over, take it back, mark it Not needed and put it back.</summary>
public sealed class ExpectedHandOverScreenTests : LocalisedContextBase
{
    private const long TASK = 1;
    private const long VIDEO = 11;
    private const long LAYOUT = 12;
    private const long NOTES = 13;
    private const long LOGO = 14;
    private const long COPY = 15;

    private static readonly PersonSummary HUDA = new(7, "Huda", "huda@example.com");
    private static readonly ExpectedRights DOING = new(CanChange: false, CanHandOver: true, CanTakeBack: false, CanMarkNotNeeded: true, CanPutBack: false);
    private static readonly DeliverableKindSummary FILE = new(31, "Video", DeliverableCarries.File, DeliverableIcon.File);
    private static readonly DeliverableKindSummary LINK = new(32, "Figma file", DeliverableCarries.Link, DeliverableIcon.Design) { LinkHost = "figma.com" };
    private static readonly AttachmentView CUT = new(51, "cut.mp4", null, 3, HasSmallCopy: false, HUDA, default, CanRemove: true);

    private static readonly ExpectedDeliverablesView LISTED = new(
    [
        new ExpectedDeliverableView(VIDEO, string.Empty, "Half a minute", FILE, null) { Rights = DOING },
        new ExpectedDeliverableView(LAYOUT, "Hero layout", string.Empty, LINK, null) { Rights = DOING },
        new ExpectedDeliverableView(NOTES, "Release notes", string.Empty, null, null) { Rights = DOING },
        new ExpectedDeliverableView(LOGO, "Logo", string.Empty, FILE, null) { State = ExpectedState.Delivered, Rights = new ExpectedRights(false, false, true, false, false), HandedOver = HandedOverView.From(CUT with { Id = 52, Name = "logo.svg" }) },
        new ExpectedDeliverableView(COPY, "Copy", string.Empty, null, null) { State = ExpectedState.NotNeeded, Rights = new ExpectedRights(false, false, false, false, true), NotNeededReason = "The page is gone" },
    ], CanAdd: false);

    private readonly StubChangeFeed _changes = new();
    private readonly StubBrowserFiles _files = new();
    private readonly StubBrowserElements _elements = new();

    public ExpectedHandOverScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserFiles>(_files);
        Services.AddSingleton<IChangeFeed>(_changes);
        Server.Answer<IExpectedDeliverableService>(service => service.HandOverAsync(default!, default));
        Server.Answer<IExpectedDeliverableService>(service => service.TakeBackAsync(default!, default));
        Server.Answer<IExpectedDeliverableService>(service => service.MarkNotNeededAsync(default!, default));
        Server.Answer<IExpectedDeliverableService>(service => service.PutBackAsync(default!, default));
        Server.Answer<IAttachmentService, long>(service => service.AddLinkAsync(default!, default), 61);
    }

    [Theory]
    [InlineData("en", "1 of 4 delivered", "Still to deliver", "Delivered", "Not needed", "Add Video", "Add Figma file for Hero layout", "Mark delivered", "Mark Release notes delivered", "Take back Logo", "Put back Copy")]
    [InlineData("ar", "سُلِّم 1 من 4", "لم يُسلَّم بعد", "سُلِّم", "غير لازم", "إضافة Video", "إضافة Figma file من أجل Hero layout", "تحديد كمُسلَّم", "تحديد Release notes كمُسلَّم", "استرجاع Logo", "إعادة Copy")]
    public void Each_state_has_its_group_and_each_missing_item_the_button_that_hands_it_over(string code, params string[] words)
    {
        UseLanguage(code);

        IRenderedComponent<TaskPane> pane = OpenPane(LISTED);

        Assert.Equal(words[0], pane.Find("#expected-progress").TextContent);
        Assert.Equal(words[1..4], pane.FindAll("#task-expected h4").Select(heading => heading.TextContent));
        Assert.Equal(words[4], Plain(pane.Find($"#hand-over-expected-{VIDEO} label").TextContent));
        Assert.Equal(words[5], Plain(pane.Find($"#hand-over-expected-{LAYOUT}-open").TextContent));
        Assert.Equal((words[6], words[7]), (pane.Find($"#hand-over-expected-{NOTES}").TextContent.Trim(), Plain(pane.Find($"#hand-over-expected-{NOTES}").GetAttribute("aria-label")!)));
        Assert.Equal(words[8], Plain(pane.Find($"#take-back-expected-{LOGO}").GetAttribute("aria-label")!));
        Assert.Equal(words[9], Plain(pane.Find($"#put-back-expected-{COPY}").GetAttribute("aria-label")!));
        Assert.Equal("logo.svg", pane.Find("#expected-delivered .attachment-name").TextContent.Trim());
        Assert.Equal("The page is gone", pane.Find("#expected-not-needed .expected-detail").TextContent);
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void An_item_that_waits_for_a_review_has_no_button_to_hand_it_over()
    {
        IRenderedComponent<TaskPane> pane = OpenPane(Only(LISTED.Items[2] with { Approver = ExpectedApproverView.From(HUDA), Rights = DOING with { CanHandOver = false } }));

        Assert.Empty(pane.FindAll(".expected-hand-over"));
        Assert.Single(pane.FindAll("#task-expected h4"));
    }

    [Fact]
    public void A_list_of_which_nothing_is_needed_counts_nothing() =>
        Assert.Empty(OpenPane(Only(LISTED.Items[4])).FindAll("#expected-progress"));

    [Fact]
    public async Task Marking_an_item_delivered_moves_it_at_once_and_keeps_the_focus_on_it()
    {
        IRenderedComponent<TaskPane> pane = OpenPane(LISTED);
        Answer(LISTED.With(NOTES, item => item.Delivered(HandedOverView.NOTHING)));

        await pane.Find($"#hand-over-expected-{NOTES}").ClickAsync();

        await pane.WaitForAssertionAsync(() => Assert.Contains("Release notes", pane.Find("#expected-delivered").TextContent));
        Assert.Equal(new HandOverForm(new ExpectedDeliverableKey(TASK, NOTES)), Assert.Single(Server.Sent<IExpectedDeliverableService, HandOverForm>(service => service.HandOverAsync(default!, default))));
        Assert.Contains(ExpectedItem.NameIdOf(NOTES), _elements.FocusedIfLost);
        Assert.Equal("-1", pane.Find($"#{ExpectedItem.NameIdOf(NOTES)}").GetAttribute("tabindex"));
    }

    [Fact]
    public async Task A_picked_file_is_sent_for_the_item()
    {
        IRenderedComponent<TaskPane> pane = OpenPane(LISTED);
        Assert.False(pane.Find($"#hand-over-expected-{VIDEO}-file").HasAttribute("multiple"));
        _files.Answer.Add(new SentFile("cut.mp4", 3, 51));
        Answer(LISTED.With(VIDEO, item => item.Delivered(HandedOverView.From(CUT))));

        await pane.Find($"#hand-over-expected-{VIDEO}-file").ChangeAsync("cut.mp4");

        Assert.Contains($"{AttachmentRoutes.EXPECTED_PARAMETER}={VIDEO}", Assert.Single(_files.Sent).Address, StringComparison.Ordinal);
        await pane.WaitForAssertionAsync(() => Assert.Contains("cut.mp4", pane.Find("#expected-delivered").TextContent));
    }

    [Theory]
    [InlineData("en", "Already on the task")]
    [InlineData("ar", "موجود في المهمة")]
    public async Task What_is_on_the_task_already_is_picked_in_one_press(string code, string already)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = OpenPane(LISTED, CUT, CUT with { Id = 53, Name = "Board", Url = "https://figma.com/board" }, CUT with { Id = 54, Name = "bad.mp4", Scan = ScanState.Infected });
        await pane.Find($"#hand-over-expected-{VIDEO}-open").ClickAsync();
        Assert.Equal(already, pane.Find($"#hand-over-expected-{VIDEO}-picks").TextContent);
        Assert.Equal(["cut.mp4"], pane.FindAll(".expected-picks button").Select(button => button.TextContent.Trim()));
        Assert.NotNull(pane.Find($"#hand-over-expected-{VIDEO}-upload-file"));
        Assert.Empty(pane.FindAll($"#hand-over-expected-{VIDEO}-submit"));
        Assert.NotEqual(Plain(pane.Find($"#hand-over-expected-{VIDEO}-open").TextContent), Plain(pane.Find($"#hand-over-expected-{VIDEO}-upload label").TextContent));
        AssertFitsAPhone(pane);

        await pane.Find($"#hand-over-expected-{VIDEO}-attachment-51").ClickAsync();

        HandOverForm sent = Assert.Single(Server.Sent<IExpectedDeliverableService, HandOverForm>(service => service.HandOverAsync(default!, default)));
        Assert.Equal((VIDEO, 51L), (sent.Expected.Id, sent.AttachmentId));
    }

    [Theory]
    [InlineData("en", "figma.com")]
    [InlineData("ar", "figma.com")]
    public async Task A_link_is_sent_for_the_item_and_one_refused_stays_typed(string code, string host)
    {
        UseLanguage(code);
        Server.Refuse<IAttachmentService>(service => service.AddLinkAsync(default!, default), Refusal.DeliverableLinkWrongHost);
        IRenderedComponent<TaskPane> pane = await OpenLinkAsync("https://example.com/hero");
        Assert.Contains(host, Plain(pane.Find($"#hand-over-expected-{LAYOUT}").TextContent), StringComparison.Ordinal);

        await pane.Find($"#hand-over-expected-{LAYOUT}-form").SubmitAsync();

        await pane.WaitForAssertionAsync(() => Assert.NotEmpty(pane.FindAll($"#hand-over-expected-{LAYOUT} [role=alert]")));
        Assert.Equal("https://example.com/hero", pane.Find($"#hand-over-expected-{LAYOUT}-url").GetAttribute("value"));
        Assert.Equal("true", pane.Find($"#hand-over-expected-{LAYOUT}-url").GetAttribute("aria-invalid"));
        await pane.WaitForAssertionAsync(() => Assert.Equal([$"hand-over-expected-{LAYOUT}-form"], _elements.RefusalsGoneTo));
        NewLinkForm sent = Assert.Single(Server.Sent<IAttachmentService, NewLinkForm>(service => service.AddLinkAsync(default!, default)));
        Assert.Equal((TASK, LAYOUT), (sent.Place.TaskId, sent.Place.ExpectedDeliverableId));
    }

    [Theory]
    [InlineData("en", "This is handed over already. It has to be taken back first.")]
    [InlineData("ar", "سُلِّم هذا المُخرَج بالفعل، ولا بد من استرجاعه أولًا.")]
    public async Task A_link_typed_for_an_item_somebody_else_handed_over_stays_to_be_copied(string code, string ending)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = await OpenLinkAsync("https://figma.com/hero");
        ExpectedDeliverablesView handedOver = LISTED.With(LAYOUT, item => item.Delivered(HandedOverView.NOTHING));
        Answer(handedOver);

        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));

        await pane.WaitForAssertionAsync(() => Assert.Equal(ending, pane.Find($"#expected-left-{LAYOUT}-ending").TextContent));
        Assert.Equal("https://figma.com/hero", pane.Find($"#expected-left-{LAYOUT} .unsent-text").TextContent);
    }

    [Fact]
    public async Task A_link_refused_as_somebody_else_was_faster_stays_to_be_copied()
    {
        IRenderedComponent<TaskPane> pane = await OpenLinkAsync("https://figma.com/hero");
        Server.Refuse<IAttachmentService>(service => service.AddLinkAsync(default!, default), Refusal.ExpectedDeliverableHandedOver);
        Answer(LISTED.With(LAYOUT, item => item.Delivered(HandedOverView.NOTHING)));

        await pane.Find($"#hand-over-expected-{LAYOUT}-form").SubmitAsync();

        await pane.WaitForAssertionAsync(() => Assert.Equal("https://figma.com/hero", pane.Find($"#expected-left-{LAYOUT} .unsent-text").TextContent));
        await pane.WaitForAssertionAsync(() => Assert.Contains($"expected-left-{LAYOUT}-ending", _elements.FocusedIfLost));
        Assert.Equal("-1", pane.Find($"#expected-left-{LAYOUT}-ending").GetAttribute("tabindex"));
    }

    [Theory]
    [InlineData("en", "Not needed", "Why is it not needed?", "Say why it is not needed.", "Mark not needed")]
    [InlineData("ar", "غير لازم", "لماذا لم يعد لازمًا؟", "اذكر لماذا لم يعد لازمًا.", "تحديد كغير لازم")]
    public async Task Marking_an_item_Not_needed_asks_why(string code, string action, string question, string missing, string submit)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = OpenPane(LISTED);
        await pane.Find($"#expected-actions-{VIDEO}-button").ClickAsync();
        Assert.Equal([action], pane.FindAll($"#expected-actions-{VIDEO}-menu button").Select(button => button.TextContent.Trim()));

        await pane.Find($"#not-needed-expected-{VIDEO}-open").ClickAsync();
        Assert.Equal(question, pane.Find($"label[for=not-needed-expected-{VIDEO}-reason]").TextContent.Trim());
        Assert.Equal(submit, pane.Find($"#not-needed-expected-{VIDEO}-submit").TextContent.Trim());
        Assert.Empty(pane.FindAll($"#hand-over-expected-{VIDEO}, #expected-actions-{VIDEO}-button"));
        AssertFitsAPhone(pane);
        await pane.Find($"#not-needed-expected-{VIDEO}-form").SubmitAsync();
        Assert.Equal(missing, pane.Find($"#not-needed-expected-{VIDEO}-reason-refusal").TextContent.Trim());

        await pane.Find($"#not-needed-expected-{VIDEO}-reason").ChangeAsync("The page is gone");
        Answer(LISTED.With(VIDEO, item => item.NotNeeded("The page is gone")));
        await pane.Find($"#not-needed-expected-{VIDEO}-form").SubmitAsync();

        await pane.WaitForAssertionAsync(() => Assert.Equal(2, pane.FindAll("#expected-not-needed > li").Count));
        NotNeededForm sent = Assert.Single(Server.Sent<IExpectedDeliverableService, NotNeededForm>(service => service.MarkNotNeededAsync(default!, default)));
        Assert.Equal((TASK, VIDEO, "The page is gone"), (sent.Expected.TaskId, sent.Expected.Id, sent.Reason));
        Assert.Empty(pane.FindAll(".unsent-text"));
        Assert.Contains(ExpectedItem.NameIdOf(VIDEO), _elements.FocusedIfLost);
    }

    [Fact]
    public async Task Cancelling_Not_needed_returns_the_focus_to_the_menu_and_the_item_to_its_buttons()
    {
        IRenderedComponent<TaskPane> pane = OpenPane(LISTED);
        await pane.Find($"#expected-actions-{VIDEO}-button").ClickAsync();
        await pane.Find($"#not-needed-expected-{VIDEO}-open").ClickAsync();

        await pane.Find($"#not-needed-expected-{VIDEO}-cancel").ClickAsync();

        Assert.Equal($"expected-actions-{VIDEO}-button", _elements.Focused[^1]);
        Assert.NotNull(pane.Find($"#hand-over-expected-{VIDEO}"));
    }

    [Theory]
    [InlineData("en", "cut.mp4 was not attached: This is handed over already. It has to be taken back first.", "Close the message about Video")]
    [InlineData("ar", "لم يُرفق cut.mp4: سُلِّم هذا المُخرَج بالفعل، ولا بد من استرجاعه أولًا.", "إغلاق الرسالة عن Video")]
    public async Task A_file_refused_after_somebody_else_moved_the_item_is_told_of_until_that_is_closed(string code, string told, string close)
    {
        UseLanguage(code);
        TaskCompletionSource gate = new();
        _files.Gate = gate.Task;
        _files.Answer.Add(new SentFile("cut.mp4", 3, Refusal: Refusal.ExpectedDeliverableHandedOver));
        IRenderedComponent<TaskPane> pane = OpenPane(LISTED);
        Task sending = pane.Find($"#hand-over-expected-{VIDEO}-file").ChangeAsync("cut.mp4");
        Answer(LISTED.With(VIDEO, item => item.Delivered(HandedOverView.NOTHING)));
        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));
        await pane.WaitForAssertionAsync(() => Assert.Equal(2, pane.FindAll("#expected-delivered > li").Count));

        gate.SetResult();
        await sending;

        await pane.WaitForAssertionAsync(() => Assert.Equal(told, Plain(pane.Find($"#expected-untaken-{VIDEO} [role=alert]").TextContent)));
        Assert.Equal(close, Plain(pane.Find($"#expected-untaken-{VIDEO}-close").GetAttribute("aria-label")!));
        AssertFitsAPhone(pane);
        await pane.Find($"#expected-untaken-{VIDEO}-close").ClickAsync();
        Assert.Empty(pane.FindAll($"#expected-untaken-{VIDEO}"));
        await pane.WaitForAssertionAsync(() => Assert.Equal(ExpectedItem.NameIdOf(VIDEO), _elements.FocusedIfLost[^1]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Discarding_words_about_an_item_that_is_gone_leaves_the_focus_in_the_list(bool canAdd)
    {
        IRenderedComponent<TaskPane> pane = await OpenLinkAsync("https://figma.com/hero");
        Answer(LISTED.Without(LAYOUT) with { CanAdd = canAdd });
        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));
        await pane.WaitForAssertionAsync(() => Assert.NotEmpty(pane.FindAll($"#expected-left-{LAYOUT}")));

        await pane.Find($"#expected-left-{LAYOUT}-discard").ClickAsync();

        await pane.WaitForAssertionAsync(() => Assert.Equal(canAdd ? "add-expected-open" : ExpectedItem.NameIdOf(VIDEO), _elements.FocusedIfLost[^1]));
        Assert.Empty(pane.FindAll($"#expected-left-{LAYOUT}"));
    }

    [Theory]
    [InlineData("removed")]
    [InlineData("not needed")]
    [InlineData("approver")]
    [InlineData("missing")]
    public async Task A_file_that_was_not_sent_is_told_of_once_whatever_became_of_the_item(string became)
    {
        TaskCompletionSource gate = new();
        _files.Gate = gate.Task;
        _files.Answer.Add(new SentFile("cut.mp4", 3));
        IRenderedComponent<TaskPane> pane = OpenPane(LISTED);
        Task sending = pane.Find($"#hand-over-expected-{VIDEO}-file").ChangeAsync("cut.mp4");
        Answer(became switch
        {
            "removed" => LISTED.Without(VIDEO),
            "not needed" => LISTED.With(VIDEO, item => item.NotNeeded("The page is gone")),
            "approver" => LISTED.With(VIDEO, item => item with { Approver = ExpectedApproverView.From(HUDA), Rights = DOING with { CanHandOver = false } }),
            _ => LISTED,
        });

        gate.SetResult();
        await sending;

        await pane.WaitForAssertionAsync(() => Assert.Equal(became == "missing" ? 1 : 0, pane.FindAll($"li:has(#expected-name-{VIDEO}) [role=alert]").Count));
        await pane.WaitForAssertionAsync(() => Assert.Contains("cut.mp4", Assert.Single(pane.FindAll("[role=alert]")).TextContent));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancelling_the_form_stops_the_file_on_its_way_without_calling_it_failed(bool isScriptMissing)
    {
        _files.Gate = new TaskCompletionSource().Task;
        _files.Answer.Add(isScriptMissing ? SentFile.UNNAMED : new SentFile("other.mp4", 3, 55));
        IRenderedComponent<TaskPane> pane = OpenPane(LISTED, CUT);
        await pane.Find($"#hand-over-expected-{VIDEO}-open").ClickAsync();
        Task sending = pane.Find($"#hand-over-expected-{VIDEO}-upload-file").ChangeAsync("other.mp4");

        await pane.Find($"#hand-over-expected-{VIDEO}-cancel").ClickAsync();

        await sending.WaitAsync(TimeSpan.FromSeconds(30), Xunit.TestContext.Current.CancellationToken);
        Assert.Empty(pane.FindAll("[role=alert]"));
        Assert.NotNull(pane.Find($"#hand-over-expected-{VIDEO}-open"));
    }

    [Fact]
    public void Only_the_approved_round_of_a_Deliverable_shows_as_handed_over()
    {
        ReviewRoundView first = ReviewRoundView.Started(HUDA, default) with { Attachments = [CUT] };
        DeliverableView deliverable = DeliverableView.Asked(new DeliverableForm { Link = "https://figma.com/hero" }, new DeliverableAsking(5, HUDA, default)) with { Outcome = ReviewOutcome.Approved, Rounds = [first] };

        Assert.Equal([CUT], HandedOverView.From(deliverable).Attachments);
        Assert.Empty(HandedOverView.From(deliverable with { Rounds = [first, first with { Number = 2, Attachments = [] }] }).Attachments);
        Assert.Equal(HandedOverView.NOTHING, HandedOverView.From(deliverable with { Outcome = ReviewOutcome.Pending }));
    }

    [Fact]
    public void Every_state_has_a_look_of_its_own_and_an_unknown_one_none()
    {
        ExpectedStateLook[] looks = Enum.GetValues<ExpectedState>().Select(ExpectedStateLook.Of).ToArray();

        Assert.Equal(looks.Length, looks.Select(look => look.MarkClass).Distinct().Count());
        Assert.Equal(ExpectedStateLook.Groups.Order(), looks.Select(look => look.Group).Distinct().Order());
        Assert.Throws<ArgumentOutOfRangeException>(() => ExpectedStateLook.Of((ExpectedState)looks.Length));
    }

    [Fact]
    public async Task Taking_back_and_putting_back_make_an_item_missing_at_once()
    {
        IRenderedComponent<TaskPane> pane = OpenPane(LISTED);
        Answer(LISTED.With(LOGO, item => item.Missing()));
        await pane.Find($"#take-back-expected-{LOGO}").ClickAsync();
        await pane.WaitForAssertionAsync(() => Assert.Empty(pane.FindAll("#expected-delivered")));

        Answer(LISTED.With(LOGO, item => item.Missing()).With(COPY, item => item.Missing()));
        await pane.Find($"#put-back-expected-{COPY}").ClickAsync();
        await pane.WaitForAssertionAsync(() => Assert.Equal(5, pane.FindAll("#expected-list > li").Count));

        Assert.Equal(new ExpectedDeliverableKey(TASK, LOGO), Assert.Single(Server.Sent<IExpectedDeliverableService, ExpectedDeliverableKey>(service => service.TakeBackAsync(default!, default))));
        Assert.Equal(new ExpectedDeliverableKey(TASK, COPY), Assert.Single(Server.Sent<IExpectedDeliverableService, ExpectedDeliverableKey>(service => service.PutBackAsync(default!, default))));
    }

    private static ExpectedDeliverablesView Only(ExpectedDeliverableView item) => new([item], CanAdd: false);

    /// <summary>A pane with <paramref name="address" /> typed as the link that hands the layout over.</summary>
    private async Task<IRenderedComponent<TaskPane>> OpenLinkAsync(string address)
    {
        IRenderedComponent<TaskPane> pane = OpenPane(LISTED);
        await pane.Find($"#hand-over-expected-{LAYOUT}-open").ClickAsync();
        await pane.Find($"#hand-over-expected-{LAYOUT}-url").ChangeAsync(address);
        return pane;
    }

    private IRenderedComponent<TaskPane> OpenPane(ExpectedDeliverablesView expected, params AttachmentView[] attachments)
    {
        Answer(expected, attachments);
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters
            .Add(component => component.TaskId, TASK)
            .AddCascadingValue(new SignedInPerson(HUDA.Id, HUDA.Name, IsWorkspaceAdmin: false, HasLetterShortcuts: false)));
        pane.WaitForElement(".task-properties");
        return WaitUntilEditable(pane);
    }

    private void Answer(ExpectedDeliverablesView expected, params AttachmentView[] attachments) =>
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.BARE_TASK_DETAIL with { Expected = expected, Attachments = attachments });

    /// <summary><paramref name="text" /> without the marks that keep a typed name's direction to itself, and with single spaces.</summary>
    private static string Plain(string text) => string.Join(' ', text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
