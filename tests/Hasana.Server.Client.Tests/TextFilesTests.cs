using Microsoft.AspNetCore.Components.Web;
using Bunit;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Drafts;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Forms;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.Navigation;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>Pictures and files that a person pastes, drops or chooses while writing a text.</summary>
public sealed class TextFilesTests : LocalisedContextBase
{
    private const string COMMENT = "#comment-body";
    private const string DESCRIPTION = "#task-description";

    private static readonly OfferedFile HERO = new("a", "hero[1].png", 5);
    private static readonly OfferedFile SONG = new("b", "song.mp3", 6);
    private static readonly OfferedFile PLAN = new("c", "plan.pdf", 7);

    private readonly StubBrowserTextArea _textArea = new();
    private readonly StubBrowserFiles _files = new();

    private EditorSettings DescriptionEditor => _textArea.Started.Single(settings => settings.ToolbarId == $"{DESCRIPTION[1..]}-toolbar");

    private IReadOnlyList<SaveDraftForm> Saves => Server.Sent<IDraftService, SaveDraftForm>(service => service.SaveDraftAsync(default!, default));

    private IReadOnlyList<RecordedCall> Added => Server.CallsTo<ICommentService>(service => service.AddCommentAsync(default!, default));

    private IReadOnlyList<TaskDescriptionForm> Described => Server.Sent<ITaskService, TaskDescriptionForm>(service => service.DescribeTaskAsync(default!, default));

    public TextFilesTests()
    {
        Services.AddSingleton<IBrowserTextArea>(_textArea);
        Services.AddSingleton<IBrowserFiles>(_files);
        _files.Answer.AddRange([new SentFile(HERO.Name, HERO.Size, 31), new SentFile(SONG.Name, SONG.Size, 32), new SentFile(PLAN.Name, PLAN.Size, 33)]);
    }

    [Fact]
    public async Task Pictures_and_audio_go_into_a_comment_and_every_file_joins_its_attachments()
    {
        IRenderedComponent<TaskPane> pane = Show();

        await _textArea.Started[0].FilesOffered([HERO, SONG, PLAN]);

        Assert.Equal([new FileInText("a", "![hero1.png](hasana:attachment/31)"), new FileInText("b", "![song.mp3](hasana:attachment/32)"), new FileInText("c", null)], _textArea.Files);
        Assert.Equal("![hero1.png](hasana:attachment/31)![song.mp3](hasana:attachment/32)", pane.Find(COMMENT).GetAttribute("value"));
        Assert.Equal(["comment-file-31", "comment-file-32", "comment-file-33"], pane.FindAll("#comment-files li").Select(file => file.Id));
        Assert.All(_files.Sent, destination => Assert.Contains($"{AttachmentRoutes.COMMENT_PARAMETER}=true", destination.Address));
    }

    [Fact]
    public async Task A_picture_goes_into_a_description_and_to_the_attachments_of_its_task()
    {
        IRenderedComponent<TaskPane> pane = Show();
        await pane.EditDescriptionAsync();

        await DescriptionEditor.FilesOffered([HERO]);

        Assert.Equal("![hero1.png](hasana:attachment/31)", pane.Find(DESCRIPTION).GetAttribute("value"));
        FileDestination destination = Assert.Single(_files.Sent);
        Assert.Equal(FileDestination.For(new AttachmentPlace { TaskId = DefaultServerAnswers.SETUP_TASK }, DefaultServerAnswers.SIZE_LIMIT), destination);
    }

    [Theory]
    [InlineData("en", "Uploading hero[1].png")]
    [InlineData("ar", "جارٍ رفع hero[1].png")]
    public void Each_file_shows_how_much_of_it_is_sent_and_posting_waits_for_it(string code, string words)
    {
        UseLanguage(code);
        TaskCompletionSource gate = new();
        _files.Gate = gate.Task;
        _files.Percent = 40;
        IRenderedComponent<TaskPane> pane = Show();
        Task sending = _textArea.Started[0].FilesOffered([HERO, PLAN]);

        pane.WaitForAssertion(() => Assert.Equal(["40", "0"], pane.FindAll($"{COMMENT}-uploads progress").Select(progress => progress.GetAttribute("value"))));
        Assert.Equal(words, pane.Find($"{COMMENT}-uploads progress").GetAttribute("aria-label")!.Replace("⁨", string.Empty).Replace("⁩", string.Empty));
        AssertFitsAPhone(pane);
        pane.Find("#comment-form").Submit();
        Assert.True(pane.Find("#comment-form button[type=submit]").HasAttribute("disabled"));
        Assert.Empty(Server.CallsTo<ICommentService>(service => service.AddCommentAsync(default!, default)));

        gate.SetResult();

        pane.WaitForAssertion(() =>
        {
            NewCommentForm added = Assert.Single(Server.Sent<ICommentService, NewCommentForm>(service => service.AddCommentAsync(default!, default)));
            Assert.Equal("![hero1.png](hasana:attachment/31)", added.Body);
            Assert.Equal([31, 33], added.AttachmentIds);
        });
        Assert.True(sending.IsCompletedSuccessfully);
        Assert.Empty(pane.FindAll($"{COMMENT}-uploads"));
    }

    [Fact]
    public async Task Signing_out_while_a_file_is_on_its_way_asks_before_the_session_ends()
    {
        StubBrowserElements elements = new();
        Services.AddSingleton<IBrowserElements>(elements);
        Server.Answer<ISignInService>(service => service.SignOutAsync(default));
        _files.Gate = new TaskCompletionSource().Task;
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        IRenderedComponent<UploadQuestion> question = Render<UploadQuestion>();
        IRenderedComponent<TaskPane> pane = Show();
        _ = _textArea.Started[0].FilesOffered([PLAN]);
        pane.WaitForAssertion(() => Assert.Contains(pane.FindComponents<NavigationLock>(), held => held.Instance.ConfirmExternalNavigation));

        await pane.InvokeAsync(() => navigation.NavigateTo("/projects"));
        Assert.EndsWith("/projects", navigation.Uri, StringComparison.Ordinal);
        Assert.Empty(elements.OpenedDialogs);
        await pane.InvokeAsync(Services.GetRequiredService<ISignOut>().SignOutAsync);

        Assert.Equal(["leave-uploads-dialog"], elements.OpenedDialogs);
        Assert.Empty(Server.CallsTo<ISignInService>(service => service.SignOutAsync(default)));
        await question.Find("#leave-uploads").ClickAsync();
        Assert.Single(Server.CallsTo<ISignInService>(service => service.SignOutAsync(default)));
        Assert.EndsWith(SignInPage.ROUTE, navigation.Uri, StringComparison.Ordinal);
        Assert.DoesNotContain(pane.FindComponents<NavigationLock>(), held => held.Instance.ConfirmExternalNavigation);
    }

    [Theory]
    [InlineData("en", "huge.mov is 20 MB, over the limit of 10 MB.")]
    [InlineData("ar", "حجم huge.mov هو 20 MB، وهو أكبر من الحد 10 MB.")]
    public void A_file_over_the_limit_says_so_and_holds_back_a_post_that_waited_for_it(string code, string words)
    {
        UseLanguage(code);
        TaskCompletionSource gate = new();
        _files.Gate = gate.Task;
        _files.Answer.Add(new SentFile("huge.mov", 20 * 1024 * 1024, Refusal: Refusal.AttachmentTooLarge));
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find(COMMENT).Input("Look");
        _ = _textArea.Started[0].FilesOffered([new OfferedFile("d", "huge.mov", 20 * 1024 * 1024)]);
        pane.Find("#comment-form").Submit();

        gate.SetResult();

        pane.WaitForAssertion(() => Assert.Equal(words, pane.Find($"{COMMENT}-field [role=alert]").TextContent.Trim()));
        Assert.Equal([new FileInText("d", null)], _textArea.Files);
        Assert.Empty(Server.CallsTo<ICommentService>(service => service.AddCommentAsync(default!, default)));

        pane.Find("#comment-form").Submit();

        pane.WaitForAssertion(() => Assert.Single(Server.CallsTo<ICommentService>(service => service.AddCommentAsync(default!, default))));
    }

    [Theory]
    [InlineData("en", "A comment can have at most 100 files and links.")]
    [InlineData("ar", "لا يزيد التعليق على 100 ملف ورابط.")]
    public void A_comment_takes_as_many_files_as_it_has_room_for_and_names_those_it_does_not_send(string code, string words)
    {
        UseLanguage(code);
        KeepDraftWithLinks(98);
        TaskCompletionSource gate = new();
        _files.Gate = gate.Task;
        IRenderedComponent<TaskPane> pane = Show();

        _ = _textArea.Started[0].FilesOffered([HERO]);
        _ = _textArea.Started[0].FilesOffered([SONG, PLAN]);

        pane.WaitForAssertion(() => Assert.Equal([PLAN.Name], Refused()));
        Assert.Equal([new FileInText(PLAN.Key, null)], _textArea.Files);
        AssertFitsAPhone(pane);
        gate.SetResult();
        pane.WaitForAssertion(() => Assert.Equal(words, pane.Find("#comment-files-full.field-hint").TextContent));
        Assert.Equal(2, _files.Sent.Count);

        _ = _textArea.Started[0].FilesOffered([PLAN]);

        pane.WaitForAssertion(() => Assert.Equal([PLAN.Name], Refused()));
        Assert.Equal(2, _files.Sent.Count);
        pane.Find("#comment-form").Submit();
        pane.WaitForAssertion(() => Assert.Equal([31, 32], Assert.Single(Server.Sent<ICommentService, NewCommentForm>(service => service.AddCommentAsync(default!, default))).AttachmentIds));
        pane.WaitForAssertion(() => Assert.Empty(Refused()));

        IEnumerable<string> Refused() => pane.FindAll($"{COMMENT}-field [role=alert]").Where(alert => alert.TextContent.Contains(words, StringComparison.Ordinal)).Select(alert => alert.QuerySelector("bdi, [dir=auto]")!.TextContent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Files_picked_while_the_editors_script_is_missing_take_the_room_there_is_once_they_are_read(bool isFilledMeanwhile)
    {
        _textArea.IsScriptMissing = true;
        TaskCompletionSource<IReadOnlyList<OfferedFile>?> taken = new();
        _files.Taken = taken.Task;
        KeepDraftWithLinks(99);
        IRenderedComponent<TaskPane> pane = Show();
        await _textArea.Started[0].FilesLeftOut();
        Assert.Single(pane.FindAll($"{COMMENT}-uploads-unreadable"));

        Task picking = pane.Find("#comment-attach-file").ChangeAsync(HERO.Name);
        await pane.WaitForAssertionAsync(() => Assert.True(pane.Find("#comment-attach-file").HasAttribute("disabled")));
        Assert.Empty(pane.FindAll($"{COMMENT}-uploads-unreadable"));
        if (isFilledMeanwhile)
        {
            await pane.Find("#comment-attach-link-url").ChangeAsync("https://example.com/100");
            await pane.Find("#comment-attach-link-form").SubmitAsync();
            await pane.WaitForAssertionAsync(() => Assert.Single(pane.FindAll("#comment-files-full")));
            Assert.Single(pane.FindAll("#comment-attach-file"));
        }

        taken.SetResult([HERO, PLAN]);
        await picking;

        await pane.WaitForAssertionAsync(() => Assert.Empty(pane.FindAll("#comment-attach")));
        await pane.WaitForAssertionAsync(() => Assert.Equal(isFilledMeanwhile ? 0 : 1, pane.FindAll("#comment-file-31").Count));
        Assert.Equal(isFilledMeanwhile ? [HERO.Name, PLAN.Name] : [PLAN.Name], pane.FindAll($"{COMMENT}-field [role=alert]").Select(alert => alert.QuerySelector("bdi, [dir=auto]")!.TextContent));
    }

    [Fact]
    public void A_file_that_stands_with_a_comment_takes_the_room_of_one_while_its_scan_is_read()
    {
        KeepDraftWithLinks(98);
        IRenderedComponent<TaskPane> pane = Show();
        AttachmentAdder adder = AdderOf(pane);
        Server.Hold<IAttachmentService, IReadOnlyDictionary<long, ScanState>>(service => service.GetBlockedAsync(default!, default));
        _ = _textArea.Started[0].FilesOffered([HERO]);
        pane.WaitForAssertion(() => Assert.Single(pane.FindAll("#comment-file-31")));
        Assert.Same(adder, AdderOf(pane));

        _ = _textArea.Started[0].FilesOffered([SONG, PLAN]);

        Assert.Equal([SONG.Name], pane.FindAll($"{COMMENT}-uploads li bdi, {COMMENT}-uploads li [dir=auto]").Select(name => name.TextContent));
        Assert.Contains(PLAN.Name, Assert.Single(pane.FindAll($"{COMMENT}-field [role=alert]")).TextContent, StringComparison.Ordinal);

        static AttachmentAdder AdderOf(IRenderedComponent<TaskPane> shown) => shown.FindComponents<AttachmentAdder>().Single(found => found.Instance.Id == "comment-attach").Instance;
    }

    [Theory]
    [InlineData("en", true)]
    [InlineData("en", false)]
    [InlineData("ar", true)]
    [InlineData("ar", false)]
    public void A_comment_takes_no_link_while_the_file_that_fills_it_is_on_its_way(string code, bool isTaken)
    {
        UseLanguage(code);
        KeepDraftWithLinks(99);
        TaskCompletionSource gate = new();
        _files.Gate = gate.Task;
        if (!isTaken)
            _files.Answer.Clear();

        IRenderedComponent<TaskPane> pane = Show();
        Assert.Single(pane.FindAll("#comment-attach-link-form"));

        _ = _textArea.Started[0].FilesOffered([HERO]);

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("#comment-attach")));
        Assert.Single(pane.FindAll("#comment-files-full.field-hint"));
        AssertFitsAPhone(pane);

        gate.SetResult();

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll($"{COMMENT}-uploads")));
        pane.WaitForAssertion(() => Assert.Equal(isTaken ? 0 : 1, pane.FindAll("#comment-attach-link-form").Count));
        Assert.Equal(isTaken ? 100 : 99, pane.FindAll("#comment-files li").Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_picture_joins_a_comment_when_the_editor_fails_or_never_answers(bool isFailing)
    {
        FakeTimeProvider clock = UseClock();
        KeepDraftWithLinks(99);
        _textArea.Putting = isFailing ? Task.FromException(new InvalidOperationException()) : new TaskCompletionSource().Task;
        IRenderedComponent<TaskPane> pane = Show();

        Task sending = _textArea.Started[0].FilesOffered([HERO]);
        if (!isFailing)
        {
            pane.WaitForAssertion(() => Assert.Single(_textArea.Files));
            Assert.Empty(pane.FindAll("#comment-attach"));
            clock.Advance(EditorFiles.ANSWER_LIMIT);
        }

        await sending.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);

        Assert.Single(pane.FindAll("#comment-file-31"));
        Assert.Empty(pane.FindAll("#comment-attach"));
    }

    [Fact]
    public async Task Taking_a_picture_out_of_the_text_keeps_it_with_the_comment()
    {
        IRenderedComponent<TaskPane> pane = Show();
        await _textArea.Started[0].FilesOffered([HERO]);

        pane.Find(COMMENT).Input("Only words");

        Assert.Single(pane.FindAll("#comment-files li"));
        Assert.Empty(Server.CallsTo<IAttachmentService>(service => service.RemoveAsync(0, default)));
    }

    [Theory]
    [InlineData("en", "This text takes no pictures or files.")]
    [InlineData("ar", "لا يقبل هذا النص صورًا أو ملفات.")]
    public async Task A_text_without_attachments_refuses_files_until_something_is_typed(string code, string words)
    {
        UseLanguage(code);
        Server.Answer<IStatusUpdateService, StatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default), DefaultServerAnswers.NO_STATUS_UPDATES);
        Server.Answer<IStatusUpdateService, ProgressSnapshot>(service => service.GetProgressAsync(0, default), new ProgressSnapshot(2, 1, 0, 0, 0));
        IRenderedComponent<StatusUpdateComposerPage> page = WaitUntilEditable(Render<StatusUpdateComposerPage>(parameters => parameters.Add(composer => composer.ProjectId, DefaultServerAnswers.LAUNCH)));
        Assert.False(_textArea.Started[0].CanTakeFiles);
        Assert.Empty(page.FindAll("#status-update-current-file-pick"));

        await _textArea.Started[0].FilesComing();
        Assert.Equal(words, page.Find("#status-update-current-uploads-refused").TextContent);
        Assert.Empty(page.FindAll("#status-update-current-uploads-picked"));
        await _textArea.Started[0].FilesOffered([HERO]);

        Assert.Equal(words, page.Find("#status-update-current-uploads-refused").TextContent);
        Assert.Empty(_files.Sent);

        page.Find("#status-update-current").Input("On track");

        Assert.Empty(page.FindAll("#status-update-current-uploads-refused"));
    }

    [Theory]
    [InlineData("en", "Picture or file")]
    [InlineData("ar", "صورة أو ملف")]
    public async Task The_bar_of_a_description_chooses_files_and_a_comment_has_its_paperclip(string code, string name)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show();
        await pane.EditDescriptionAsync();
        Assert.Equal(name, pane.Find($"{DESCRIPTION}-file-pick").GetAttribute("aria-label"));
        Assert.Empty(pane.FindAll($"{COMMENT}-file-pick"));

        pane.Find($"{DESCRIPTION}-file-pick").Click();

        Assert.Single(_files.Opened);
        Assert.True(pane.Find($"{DESCRIPTION}-field input[type=file]").HasAttribute("hidden"));
    }

    [Theory]
    [InlineData("en", "What you picked was not sent. Check your connection and try again.")]
    [InlineData("ar", "لم يُرسل ما اخترته. تحقق من الاتصال ثم أعد المحاولة.")]
    public async Task Files_chosen_in_the_bar_while_the_editors_script_is_missing_are_told_of_and_go_in_when_chosen_again(string code, string words)
    {
        UseLanguage(code);
        _textArea.IsScriptMissing = true;
        IRenderedComponent<TaskPane> pane = Show();
        await pane.EditDescriptionAsync();

        await ChooseAsync(pane);

        Assert.Equal(words, pane.Find($"{DESCRIPTION}-field [role=alert]").TextContent.Trim());

        _files.Taken = Task.FromResult<IReadOnlyList<OfferedFile>?>([HERO]);
        await ChooseAsync(pane);

        await pane.WaitForAssertionAsync(() => Assert.EndsWith("![hero1.png](hasana:attachment/31)", pane.Find(DESCRIPTION).GetAttribute("value")!.TrimEnd(), StringComparison.Ordinal));
        Assert.Empty(pane.FindAll($"{DESCRIPTION}-field [role=alert]"));
        Assert.Single(_files.Sent);
    }

    [Fact]
    public async Task Files_chosen_while_earlier_ones_wait_for_the_editor_are_kept_apart_from_them()
    {
        TaskCompletionSource loading = new();
        _textArea.Offering = loading.Task;
        IRenderedComponent<TaskPane> pane = Show();
        await pane.EditDescriptionAsync();

        Task first = ChooseAsync(pane);
        await pane.WaitForAssertionAsync(() => Assert.Equal(2, pane.FindAll($"{DESCRIPTION}-field input[type=file]").Count));
        JSInterop.VerifyFocusAsyncInvoke();
        Task second = ChooseAsync(pane);

        Assert.Equal(2, _files.Opened.Select(source => source.Id).Distinct().Count());
        Assert.Single(pane.FindAll($"{DESCRIPTION}-uploads-picked"));
        loading.SetResult();
        await first;
        await second;
        await pane.WaitForAssertionAsync(() => Assert.Single(pane.FindAll($"{DESCRIPTION}-field input[type=file]")));
        Assert.Empty(pane.FindAll($"{DESCRIPTION}-uploads-picked"));
    }

    [Fact]
    public async Task The_form_waits_for_all_files_chosen_when_the_later_ones_are_taken_first()
    {
        TaskCompletionSource<IReadOnlyList<OfferedFile>?> earlier = new();
        _textArea.IsScriptMissing = true;
        IRenderedComponent<TaskPane> pane = Show();
        await pane.EditDescriptionAsync();
        _files.Taken = earlier.Task;
        Task first = ChooseAsync(pane);
        await pane.WaitForAssertionAsync(() => Assert.Equal(2, pane.FindAll($"{DESCRIPTION}-field input[type=file]").Count));

        _files.Taken = Task.FromResult<IReadOnlyList<OfferedFile>?>([PLAN]);
        await ChooseAsync(pane);

        await pane.WaitForAssertionAsync(() => Assert.Single(pane.FindAll($"{DESCRIPTION}-uploads-picked")));
        earlier.SetResult([HERO]);
        await first;
        await pane.WaitForAssertionAsync(() => Assert.Empty(pane.FindAll($"{DESCRIPTION}-uploads-picked")));
        Assert.Equal(2, _files.Sent.Count);
    }

    [Theory]
    [InlineData("en", "Small", "Medium", "Full width")]
    [InlineData("ar", "صغيرة", "متوسطة", "بعرض النص")]
    public async Task A_selected_picture_offers_its_sizes_at_the_cursor(string code, string small, string medium, string full)
    {
        UseLanguage(code);
        _textArea.Answer = "![hero.png](hasana:attachment/31?size=full)";
        IRenderedComponent<TaskPane> pane = Show();

        await _textArea.Started[0].PictureSelected(PictureSize.Medium);

        Assert.Equal([small, medium, full], pane.FindAll($"{COMMENT}-picture-sizes button").Select(button => button.TextContent));
        Assert.Equal(["false", "true", "false"], pane.FindAll($"{COMMENT}-picture-sizes button").Select(button => button.GetAttribute("aria-pressed")));
        Assert.Equal($"{COMMENT[1..]}-picture-sizes", _textArea.Boxes[^1]!.Id);

        pane.Find($"{COMMENT}-picture-sizes-full").Click();

        Assert.Equal([PictureSize.Full], _textArea.Sizes);
        Assert.Equal("true", pane.Find($"{COMMENT}-picture-sizes-full").GetAttribute("aria-pressed"));
        Assert.Equal(_textArea.Answer, pane.Find(COMMENT).GetAttribute("value"));

        await _textArea.Started[0].PictureSelected(null);

        Assert.Empty(pane.FindAll($"{COMMENT}-picture-sizes"));
        Assert.Null(_textArea.Boxes[^1]);
    }

    [Theory]
    [InlineData("en", ScanState.Scanning, "Scanning for malware")]
    [InlineData("ar", ScanState.Scanning, "جارٍ الفحص من البرامج الضارة")]
    public async Task A_file_that_is_not_ready_says_where_it_stands(string code, ScanState scan, string words)
    {
        UseLanguage(code);
        Server.Answer<IAttachmentService, IReadOnlyDictionary<long, ScanState>>(service => service.GetBlockedAsync(default!, default), new Dictionary<long, ScanState> { [31] = scan });
        Show();

        IReadOnlyDictionary<long, FileState> states = await _textArea.Started[0].FindFileStates([31, 32]);

        Assert.Equal(words, Assert.Single(states).Value.Words);
        Assert.Equal([31, 32], Assert.Single(Server.Sent<IAttachmentService, long[]>(service => service.GetBlockedAsync(default!, default))));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Files_are_marked_as_not_sent_when_the_size_limit_cannot_be_read_or_never_comes(bool isFailing)
    {
        UseLanguage("en");
        FakeTimeProvider clock = UseClock();
        if (isFailing)
            Server.Fault<IAttachmentService, long>(service => service.GetSizeLimitAsync(default), new HttpRequestException());
        else
            Server.Hold<IAttachmentService, long>(service => service.GetSizeLimitAsync(default));
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find(COMMENT).Input("Look");

        Task sending = _textArea.Started[0].FilesOffered([HERO, PLAN]);
        if (!isFailing)
            pane.Find("#comment-form").Submit();

        clock.Advance(EditorFiles.ANSWER_LIMIT);
        await sending;

        pane.WaitForAssertion(() => Assert.Equal(2, pane.FindAll($"{COMMENT}-field [role=alert]").Count));
        Assert.Equal([new FileInText("a", null), new FileInText("c", null)], _textArea.Files);
        Assert.Empty(pane.FindAll($"{COMMENT}-uploads"));
        Assert.Empty(_files.Sent);
        Assert.Empty(Added);
        Assert.False(pane.Find("#comment-form button[type=submit]").HasAttribute("disabled"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Every_file_goes_into_a_comment_when_their_scans_cannot_be_read_or_never_come(bool isFailing)
    {
        FakeTimeProvider clock = UseClock();
        IRenderedComponent<TaskPane> pane = Show();
        if (isFailing)
            Server.Fault<IAttachmentService, IReadOnlyDictionary<long, ScanState>>(service => service.GetBlockedAsync(default!, default), new HttpRequestException());
        else
            Server.Hold<IAttachmentService, IReadOnlyDictionary<long, ScanState>>(service => service.GetBlockedAsync(default!, default));

        Task sending = _textArea.Started[0].FilesOffered([HERO, PLAN]);
        for (int file = 0; file < 2; file++)
        {
            int least = file + 1;
            pane.WaitForAssertion(() => Assert.True(pane.FindAll("#comment-files li").Count >= least));
            clock.Advance(EditorFiles.ANSWER_LIMIT);
        }

        await sending.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);

        Assert.Equal(["comment-file-31", "comment-file-33"], pane.FindAll("#comment-files li").Select(file => file.Id));
    }

    [Theory]
    [InlineData("en", "A picture could not be pasted. Copy it on its own, or attach it as a file.")]
    [InlineData("ar", "تعذّر لصق صورة. انسخها وحدها، أو أرفقها ملفًا.")]
    public async Task A_paste_whose_picture_cannot_be_read_says_so_until_something_is_typed(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show();

        await _textArea.Started[0].FilesLeftOut();
        await _textArea.Started[0].FilesOffered([PLAN]);
        await _textArea.Started[0].FilesLeftOut();

        Assert.Equal(words, pane.Find($"{COMMENT}-uploads-unreadable").TextContent);
        AssertFitsAPhone(pane);

        pane.Find(COMMENT).Input("Look");

        Assert.Empty(pane.FindAll($"{COMMENT}-uploads-unreadable"));
    }

    [Fact]
    public async Task A_picture_that_arrives_after_the_pane_closed_is_kept_with_its_file_in_the_draft_of_the_comment()
    {
        TaskCompletionSource gate = new();
        _files.Gate = gate.Task;
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find(COMMENT).Input("Look");
        Task sending = _textArea.Started[0].FilesOffered([HERO]);
        await CloseAsync();

        gate.SetResult();
        await sending;

        SaveDraftForm kept = Saves[^1];
        Assert.Equal("Look ![hero1.png](hasana:attachment/31) ", kept.Text);
        Assert.Equal([31], kept.AttachmentIds);
    }

    [Fact]
    public async Task A_picture_that_arrives_after_the_pane_closed_joins_what_was_typed_in_the_draft_since()
    {
        TaskCompletionSource gate = new();
        _files.Gate = gate.Task;
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find(COMMENT).Input("Look");
        Task sending = _textArea.Started[0].FilesOffered([HERO]);
        await CloseAsync();
        Server.Answer<IDraftService, FoundDraft>(service => service.GetDraftAsync(default, default), new FoundDraft(new DraftView("Look again", 7, false, [], [])));

        gate.SetResult();
        await sending;

        Assert.Equal(("Look again ![hero1.png](hasana:attachment/31) ", 7), (Saves[^1].Text, Saves[^1].BaseVersion));
    }

    [Fact]
    public async Task A_picture_that_arrives_after_the_pane_closed_goes_to_the_end_of_the_description_as_it_is_saved_by_then()
    {
        TaskCompletionSource gate = new();
        _files.Gate = gate.Task;
        IRenderedComponent<TaskPane> pane = Show();
        await pane.EditDescriptionAsync();
        pane.Find(DESCRIPTION).Input("Rig it");
        Task sending = DescriptionEditor.FilesOffered([HERO]);
        _textArea.IsGone = true;
        await DisposeComponentsAsync();
        Server.Answer<ITaskService>(service => service.AddToTaskDescriptionAsync(default!, default));

        gate.SetResult();
        await sending;

        Assert.Equal(["Rig it"], Described.Select(form => form.Description));
        TaskDescriptionAdditionForm added = Assert.Single(Server.Sent<ITaskService, TaskDescriptionAdditionForm>(service => service.AddToTaskDescriptionAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.SETUP_TASK, "![hero1.png](hasana:attachment/31)"), (added.TaskId, added.Markdown));
    }

    [Fact]
    public async Task A_comment_posted_while_its_editor_loads_waits_for_each_file_pasted_into_it()
    {
        IRenderedComponent<TaskPane> pane = Show();
        await _textArea.Started[0].FilesComing();
        await _textArea.Started[0].FilesComing();
        Assert.Single(pane.FindAll($"{COMMENT}-uploads-picked"));

        Task posting = pane.Find("#comment-form").SubmitAsync();
        await _textArea.Started[0].FilesOffered([HERO]);
        Assert.Empty(Added);
        await _textArea.Started[0].FilesOffered([PLAN]);
        await posting;

        Assert.Equal([31, 33], Assert.Single(Server.Sent<ICommentService, NewCommentForm>(service => service.AddCommentAsync(default!, default))).AttachmentIds);
        Assert.Empty(pane.FindAll($"{COMMENT}-uploads-picked"));
    }

    [Theory]
    [InlineData("en", "What you picked was not sent. Check your connection and try again.")]
    [InlineData("ar", "لم يُرسل ما اخترته. تحقق من الاتصال ثم أعد المحاولة.")]
    public async Task A_comment_stays_when_the_files_its_editor_told_of_never_come(string code, string told)
    {
        UseLanguage(code);
        FakeTimeProvider clock = UseClock();
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find(COMMENT).Input("Look");
        await _textArea.Started[0].FilesComing();
        Task posting = pane.Find("#comment-form").SubmitAsync();

        clock.Advance(EditorFiles.OFFER_LIMIT);
        await posting;

        Assert.Equal(told, pane.Find($"{COMMENT}-field [role=alert]").TextContent.Trim());
        Assert.Empty(pane.FindAll($"{COMMENT}-uploads-picked"));
        Assert.Empty(Added);

        await pane.Find("#comment-form").SubmitAsync();

        Assert.Single(Added);
    }

    [Fact]
    public async Task A_comment_whose_pane_closes_before_its_editor_loads_stays_in_the_draft()
    {
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find(COMMENT).Input("Look");
        await _textArea.Started[0].FilesComing();
        Task posting = pane.Find("#comment-form").SubmitAsync();

        await CloseAsync();
        await posting;

        Assert.Empty(Added);
        Assert.Equal("Look", Saves[^1].Text);
    }

    [Fact]
    public async Task Leaving_a_description_waits_for_its_files_unless_the_person_returns_to_it()
    {
        TaskCompletionSource gate = new();
        _files.Gate = gate.Task;
        IRenderedComponent<TaskPane> pane = Show();
        await pane.EditDescriptionAsync();
        Task sending = DescriptionEditor.FilesOffered([HERO]);
        Task leaving = pane.LeaveTextAsync(_textArea, DESCRIPTION[1..]);
        Assert.False(leaving.IsCompleted);
        await pane.Find("#task-description-section").TriggerEventAsync("onfocusin", new FocusEventArgs());

        gate.SetResult();
        await sending;
        await leaving;

        Assert.NotEmpty(pane.FindAll(DESCRIPTION));
        await pane.LeaveTextAsync(_textArea, DESCRIPTION[1..]);
        Assert.Equal("![hero1.png](hasana:attachment/31)", Assert.Single(Described).Description);
    }

    [Fact]
    public void What_is_typed_while_a_comment_is_added_stays_in_the_composer()
    {
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find(COMMENT).Input("Look");
        TaskCompletionSource<long> adding = Server.Hold<ICommentService, long>(service => service.AddCommentAsync(default!, default));
        pane.Find("#comment-form").Submit();
        Assert.Equal(string.Empty, pane.Find(COMMENT).GetAttribute("value"));
        pane.Find(COMMENT).Input("Look there");
        adding.SetResult(101);

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("#comment-form button[type=submit][disabled]")));
        Assert.Equal("Look there", pane.Find(COMMENT).GetAttribute("value"));
    }

    [Fact]
    public async Task Removing_a_file_of_a_comment_takes_it_out_of_the_text_where_it_stands()
    {
        IRenderedComponent<TaskPane> pane = Show();
        await _textArea.Started[0].FilesOffered([HERO]);
        _textArea.Answer = "Look";

        pane.Find("#comment-file-31 button").Click();

        Assert.Equal(["hasana:attachment/31"], _textArea.Removed);
        Assert.Equal("Look", pane.Find(COMMENT).GetAttribute("value"));
        Assert.Empty(pane.FindAll("#comment-files li"));
    }

    /// <summary>Presses the file button in the bar of the description, and picks a file.</summary>
    private static async Task ChooseAsync(IRenderedComponent<TaskPane> pane)
    {
        await pane.WaitForElement($"{DESCRIPTION}-file-pick").ClickAsync();
        await pane.WaitForElements($"{DESCRIPTION}-field input[type=file]")[^1].ChangeAsync(HERO.Name);
    }

    /// <summary>Has the server keep a draft of the comment with <paramref name="count" /> links.</summary>
    private void KeepDraftWithLinks(int count)
    {
        DraftView draft = new("Look", 1, false, [], Enumerable.Range(1, count).Select(number => new DraftLinkView($"https://example.com/{number}", $"Link {number}")).ToList());
        Server.Answer<IDraftService, FoundDraft>(service => service.GetDraftAsync(default, default), new FoundDraft(draft));
    }

    private FakeTimeProvider UseClock()
    {
        FakeTimeProvider clock = new(DefaultServerAnswers.POSTED);
        Services.AddSingleton<TimeProvider>(clock);
        return clock;
    }

    /// <summary>Takes the task pane off the page, with the draft it saves kept as version 1.</summary>
    private async Task CloseAsync()
    {
        _textArea.IsGone = true;
        await DisposeComponentsAsync();
        SaveDraftForm saved = Saves[^1];
        Server.Answer<IDraftService, FoundDraft>(service => service.GetDraftAsync(default, default), new FoundDraft(new DraftView(saved.Text, 1, false, [], [])));
    }

    private IRenderedComponent<TaskPane> Show() => WaitUntilEditable(Render<TaskPane>(parameters => parameters
        .Add(pane => pane.TaskId, DefaultServerAnswers.SETUP_TASK)
        .AddCascadingValue(DefaultServerAnswers.ADMIN)));
}
