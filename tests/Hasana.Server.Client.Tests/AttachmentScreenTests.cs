using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Drafts;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Reviews;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Forms;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.Shortcuts;
using Hasana.Server.Client.Tests.Extensions;
using Hasana.Server.Client.Uploads;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class AttachmentScreenTests : LocalisedContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;

    private static readonly PersonSummary HUDA = new(7, "Huda Karim", "huda@alnoor.example");

    private static readonly OfferedFile HERO = new("a", "hero.png", 5);

    private readonly StubBrowserFiles _files = new();
    private readonly StubBrowserTextArea _textAreas = new();
    private readonly StubChangeFeed _changes = new();

    private IReadOnlyList<NewCommentForm> AddedComments => Server.Sent<ICommentService, NewCommentForm>(service => service.AddCommentAsync(default!, default)).ToList();

    public AttachmentScreenTests()
    {
        Services.AddSingleton<IChangeFeed>(_changes);
        Services.AddSingleton<IBrowserFiles>(_files);
        Services.AddSingleton<IBrowserTextArea>(_textAreas);
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
    }

    [Theory]
    [InlineData("en", "Attachments", "Attach file", "Add link", "Remove hero.png")]
    [InlineData("ar", "المرفقات", "إرفاق ملف", "إضافة رابط", "إزالة hero.png")]
    public void The_pane_lists_the_tasks_files_and_links_and_offers_to_add_more(string code, string heading, string attach, string link, string remove)
    {
        UseLanguage(code);
        Attached(File(1, ("hero.png", true)), Link(2, ("Brief", "https://drive.example/brief")));

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(heading, pane.Find("#task-attachments h3").TextContent.Trim());
        Assert.Equal(["/api/app/attachments/1", "https://drive.example/brief"], pane.FindAll("#task-files a").Select(anchor => anchor.GetAttribute("href")));
        Assert.All(pane.FindAll("#task-files a"), anchor => Assert.Equal(("_blank", "noopener"), (anchor.GetAttribute("target"), anchor.GetAttribute("rel"))));
        Assert.Equal("/api/app/attachments/1/small", pane.Find("#task-files-1 img").GetAttribute("src"));
        Assert.Equal("2 KB", pane.Find("#task-files-1 span[dir=ltr]").TextContent);
        Assert.Equal(attach, pane.Find("#task-attach label span").TextContent);
        Assert.Equal(link, pane.Find("#task-attach-link-open").TextContent.Trim());
        Assert.Equal(remove, pane.Find("#remove-task-files-1").GetAttribute("aria-label")!.Replace("⁨", string.Empty).Replace("⁩", string.Empty));
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void Only_a_file_the_viewer_shows_is_marked_to_open_there_in_the_list_and_on_a_comment_being_written()
    {
        UseLanguage("en");
        Attached(File(1, ("hero.png", true)), File(2, ("drawing.svg", false)), File(3, ("take.mp4", false)), File(4, ("theme.mp3", false)), File(5, ("brief.pdf", false)),
            File(6, ("notes.docx", false)), Link(7, ("shot.png", "https://drive.example/shot.png")));
        _files.Answer.AddRange([new SentFile("draft.png", 1, 8), new SentFile("draft.zip", 1, 9)]);
        _textAreas.Picked.AddRange([new OfferedFile("a", "draft.png", 1), new OfferedFile("b", "draft.zip", 1)]);

        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#comment-attach-file").Change("draft.png");

        Assert.Equal(["1", "2", "3", "4", null, null, null], pane.FindAll("#task-files a").Select(link => link.GetAttribute(ViewerLinkMarkup.ATTRIBUTE)));
        Assert.Equal([("/api/app/attachments/8", "8"), ("/api/app/attachments/9", null)],
            pane.FindAll("#comment-files a").Select(link => (link.GetAttribute("href"), link.GetAttribute(ViewerLinkMarkup.ATTRIBUTE))));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void Only_a_picture_with_a_small_copy_shows_it_and_the_rest_show_the_icon_of_their_kind(string code)
    {
        UseLanguage(code);
        Attached(File(1, ("hero.png", true)), File(2, ("new.png", false)), File(3, ("drawing.svg", false)), File(4, ("take.mp4", false)), File(5, ("brief.pdf", false)),
            Link(6, ("shot.png", "https://drive.example/shot.png")), File(7, ("held.png", true)) with { Scan = ScanState.Scanning });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal("/api/app/attachments/1/small", Assert.Single(pane.FindAll("#task-files img")).GetAttribute("src"));
        IconName[] icons = [IconName.Image, IconName.Image, IconName.Video, IconName.File, IconName.Link, IconName.Image];
        Assert.Equal(icons.Select(icon => Render<Icon>(parameters => parameters.Add(shown => shown.Name, icon)).FindAll("path").Select(path => path.GetAttribute("d"))),
            pane.FindAll("#task-files span.attachment-thumb").Select(thumb => thumb.QuerySelectorAll("path").Select(path => path.GetAttribute("d"))));
    }

    [Fact]
    public void A_file_is_taken_off_only_where_the_server_allows_it_and_adding_only_where_the_task_may_change()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = false, Attachments = [File(1, ("hero.png", true)) with { CanRemove = false }] });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Single(pane.FindAll("#task-files-1"));
        Assert.Empty(pane.FindAll("#remove-task-files-1"));
        Assert.Empty(pane.FindAll("#task-attach"));
    }

    [Theory]
    [InlineData("en", "Remove brief.pdf? A workspace admin can restore it for 30 days.", "Remove", "Keep it")]
    [InlineData("ar", "هل تريد إزالة brief.pdf؟ يستطيع مسؤول مساحة العمل استعادته خلال 30 يومًا.", "إزالة", "إبقاؤه")]
    public void Taking_an_attachment_off_asks_in_its_place(string code, string question, string remove, string keep)
    {
        UseLanguage(code);
        Attached(File(1, ("brief.pdf", false)));
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#remove-task-files-1").Click();

        Assert.Equal(question, pane.Find("#remove-task-files-1-question").TextContent.Trim());
        Assert.Equal([remove, keep], pane.FindAll("#task-files-1 button").Select(button => button.TextContent.Trim()));
        AssertFitsAPhone(pane);
        pane.Find("#remove-task-files-1-keep").Click();
        Assert.Single(pane.FindAll("#remove-task-files-1"));
        Assert.Empty(Server.CallsTo<IAttachmentService>(service => service.RemoveAsync(0, default)));
    }

    [Fact]
    public void The_button_that_attaches_a_link_has_another_icon_than_the_editors_link_button()
    {
        UseLanguage("en");

        IRenderedComponent<TaskPane> pane = Show();

        string? link = Render<Icon>(parameters => parameters.Add(shown => shown.Name, IconName.Link)).Find("path").GetAttribute("d");
        Assert.NotEqual(link, pane.Find("#comment-attach-link-open path").GetAttribute("d"));
    }

    [Fact]
    public void A_file_taken_off_leaves_at_once_and_comes_back_with_the_reason_when_that_is_refused()
    {
        UseLanguage("en");
        Attached(File(1, ("hero.png", true)));
        TaskCompletionSource<object?> removing = Server.Hold<IAttachmentService>(service => service.RemoveAsync(0, default));
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#remove-task-files-1").Click();
        pane.Find("#remove-task-files-1-confirm").Click();
        Assert.Empty(pane.FindAll("#task-files-1"));
        Assert.Equal([1], Server.Sent<IAttachmentService, long>(service => service.RemoveAsync(0, default)));

        removing.SetException(new RefusedException(Refusal.AttachmentChangeNotAllowed));
        pane.WaitForAssertion(() => Assert.Contains("Only the comment's author can remove this.", pane.Find("#task-attachments").TextContent));
        Assert.Single(pane.FindAll("#task-files-1"));
    }

    [Theory]
    [InlineData("en", "Scanning for malware", "Blocked: malware found", "Could not be scanned")]
    [InlineData("ar", "جارٍ الفحص من البرامج الضارة", "محظور: وُجد برنامج ضار", "تعذّر فحصه")]
    public void A_file_that_is_not_ready_is_named_and_marked_with_no_way_to_open_it(string code, string scanning, string infected, string unscannable)
    {
        UseLanguage(code);
        Attached(File(1, ("hero.png", true)) with { Scan = ScanState.Scanning }, File(2, ("virus.exe", false)) with { Scan = ScanState.Infected },
            File(3, ("huge.mov", false)) with { Scan = ScanState.Unscannable });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Empty(pane.FindAll("#task-files a"));
        Assert.Empty(pane.FindAll("#task-files img"));
        Assert.Equal([scanning, infected, unscannable], pane.FindAll("#task-files .scan-state").Select(badge => badge.TextContent.Trim()));
        Assert.Equal(3, pane.FindAll("#task-files [id^=remove-task-files-]").Count);
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Scanning for malware")]
    [InlineData("ar", "جارٍ الفحص من البرامج الضارة")]
    public void A_picture_in_text_that_is_not_ready_holds_its_place_with_its_name_and_why(string code, string scanning)
    {
        UseLanguage(code);

        IRenderedComponent<RichHtml> text = Render<RichHtml>(parameters => parameters.Add(html => html.Html,
            $"<p>{Blocked(ScanState.Scanning)}</p>"));

        Assert.Equal($"hero.png {scanning}", text.Find(".mention-blocked-image").TextContent);
    }

    [Theory]
    [InlineData(ScanState.Scanning, "badge-ghost")]
    [InlineData(ScanState.Infected, "badge-error")]
    [InlineData(ScanState.Unscannable, "badge-error")]
    public void A_file_that_is_not_ready_looks_the_same_in_text_as_in_the_list(ScanState scan, string colour)
    {
        UseLanguage("en");
        Attached(File(1, ("hero.png", true)) with { Scan = scan });

        IRenderedComponent<TaskPane> pane = Show();
        IRenderedComponent<RichHtml> text = Render<RichHtml>(parameters => parameters.Add(html => html.Html, Blocked(scan)));

        Assert.Contains(colour, pane.Find("#task-files .scan-state").ClassList);
        Assert.Contains(colour, text.Find(".scan-state").ClassList);
    }

    [Fact]
    public void The_pane_reads_the_task_while_its_live_updates_are_never_answered()
    {
        UseLanguage("en");
        _changes.Held = new TaskCompletionSource();

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, TASK).AddCascadingValue(DefaultServerAnswers.ADMIN));

        pane.WaitForAssertion(() => Assert.NotEmpty(Server.CallsTo<ITaskService>(service => service.GetTaskAsync(0, default))));
    }

    [Fact]
    public async Task The_composer_reads_and_leaves_while_its_live_updates_are_never_answered()
    {
        UseLanguage("en");
        _changes.Held = new TaskCompletionSource();
        _changes.IsReadyAtOnce = true;

        IRenderedComponent<CommentComposer> composer = Render<CommentComposer>(parameters => parameters
            .Add(shown => shown.TaskId, TASK).Add(shown => shown.ProjectId, null).Add(shown => shown.Add, (_, send) => send()));

        composer.WaitForAssertion(() => Assert.NotEmpty(Server.CallsTo<IDraftService>(service => service.GetDraftAsync(default, default))));
        await composer.InvokeAsync(() => composer.Instance.DisposeAsync().AsTask()).WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken);
    }

    [Fact]
    public void The_composer_reads_its_draft_only_once_it_hears_of_changes()
    {
        UseLanguage("en");
        _changes.Held = new TaskCompletionSource();

        IRenderedComponent<CommentComposer> composer = Render<CommentComposer>(parameters => parameters
            .Add(shown => shown.TaskId, TASK).Add(shown => shown.ProjectId, null).Add(shown => shown.Add, (_, send) => send()));
        Assert.Empty(Server.CallsTo<IDraftService>(service => service.GetDraftAsync(default, default)));

        _changes.Held.SetResult();
        composer.WaitForAssertion(() => Assert.NotEmpty(Server.CallsTo<IDraftService>(service => service.GetDraftAsync(default, default))));
    }

    [Theory]
    [InlineData("en", "Scanning for malware")]
    [InlineData("ar", "جارٍ الفحص من البرامج الضارة")]
    public void A_file_picked_for_a_comment_is_marked_while_it_is_scanned(string code, string scanning)
    {
        UseLanguage(code);
        _files.Answer.Add(new SentFile("hero.png", 5, 31));
        _textAreas.Picked.Add(new OfferedFile("a", "hero.png", 5));
        Server.Answer<IAttachmentService, IReadOnlyDictionary<long, ScanState>>(service => service.GetBlockedAsync(default!, default),
            new Dictionary<long, ScanState> { [31] = ScanState.Scanning });
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#comment-attach-file").Change("hero.png");

        Assert.Equal(scanning, pane.Find("#comment-file-31 .scan-state").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "#task-description", LiveItemKind.Task)]
    [InlineData("en", "#comment-body", LiveItemKind.Drafts)]
    [InlineData("ar", "#comment-body", LiveItemKind.Task)]
    [InlineData("ar", "#task-description", LiveItemKind.Task)]
    public async Task A_picture_in_a_text_being_written_is_asked_for_again_as_its_scan_ends(string code, string editor, LiveItemKind kind)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show();
        await pane.EditDescriptionAsync();
        pane.Find(editor).Input("![hero.png](hasana:attachment/31)");
        int before = _textAreas.FileRefreshCount;

        long id = kind == LiveItemKind.Task ? TASK : DefaultServerAnswers.ADMIN.Id;
        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(kind, id)));

        pane.WaitForAssertion(() => Assert.True(_textAreas.FileRefreshCount > before));
    }

    [Theory]
    [InlineData("en", "huge.mov is 20 MB, over the limit of 10 MB.", "take.mp4 was not attached: This round is over.")]
    [InlineData("ar", "حجم huge.mov هو 20 MB، وهو أكبر من الحد 10 MB.", "لم يُرفق take.mp4: انتهت هذه الجولة.")]
    public void Picked_files_go_to_the_task_and_each_one_not_taken_says_why(string code, string tooLarge, string refused)
    {
        UseLanguage(code);
        _files.Answer.AddRange([new SentFile("huge.mov", 20 * 1024 * 1024, Refusal: Refusal.AttachmentTooLarge), new SentFile("take.mp4", 5, Refusal: Refusal.ReviewRoundOver)]);
        Picked(new OfferedFile("a", "huge.mov", 20 * 1024 * 1024), new OfferedFile("b", "take.mp4", 5));
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#task-attach-file").Change("huge.mov");

        Assert.Equal(2, _files.Sent.Count);
        Assert.All(_files.Sent, destination => Assert.Equal(FileDestination.For(new AttachmentPlace { TaskId = TASK }, DefaultServerAnswers.SIZE_LIMIT), destination));
        Assert.Equal([tooLarge, refused], pane.FindAll("#task-uploads [role=alert]").Select(alert => alert.TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", "What you picked was not sent. Check your connection and try again.")]
    [InlineData("ar", "لم يُرسل ما اخترته. تحقق من الاتصال ثم أعد المحاولة.")]
    public async Task Files_whose_script_does_not_load_are_told_of_until_they_are_picked_again(string code, string told)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show();

        await pane.Find("#task-attach-file").ChangeAsync("hero.png");

        Assert.Equal(told, pane.Find("#task-uploads [role=alert]").TextContent.Trim());
        AssertFitsAPhone(pane);

        TaskCompletionSource gate = new();
        _files.Gate = gate.Task;
        _files.Answer.Add(new SentFile("hero.png", 5, 31));
        Picked(HERO);
        await pane.Find("#task-attach-file").ChangeAsync("hero.png");
        await pane.WaitForAssertionAsync(() => Assert.Empty(pane.FindAll("#task-uploads [role=alert]")));
        gate.SetResult();

        await pane.WaitForAssertionAsync(() => Assert.Empty(pane.FindAll("#task-uploads li, #task-uploads [role=alert]")));
        Assert.Single(_files.Sent);
    }

    [Fact]
    public async Task Files_picked_while_the_size_limit_cannot_be_read_are_told_of_and_can_be_picked_again()
    {
        UseLanguage("en");
        Server.Answer<IAttachmentService, long>(service => service.GetSizeLimitAsync(default), () => throw new HttpRequestException());
        Picked(HERO);
        IRenderedComponent<TaskPane> pane = Show();

        await pane.Find("#task-attach-file").ChangeAsync("hero.png");

        Assert.Equal("hero.png was not attached: it could not be sent. Check your connection and try again.", pane.Find("#task-uploads [role=alert]").TextContent.Trim());
        Assert.Empty(_files.Sent);
        Assert.False(pane.Find("#task-attach-file").HasAttribute("disabled"));
    }

    [Theory]
    [InlineData("en", "What you picked was not sent. Check your connection and try again.")]
    [InlineData("ar", "لم يُرسل ما اخترته. تحقق من الاتصال ثم أعد المحاولة.")]
    public async Task Files_picked_for_a_comment_whose_editor_is_missing_are_told_of_and_join_it_once_they_are_sent(string code, string told)
    {
        UseLanguage(code);
        _textAreas.IsScriptMissing = true;
        IRenderedComponent<TaskPane> pane = Show();

        await pane.Find("#comment-attach-file").ChangeAsync("hero.png");
        Assert.Equal(told, pane.Find("#comment-body-field [role=alert]").TextContent.Trim());
        Assert.Equal(1, _files.DroppedCount);
        Assert.False(pane.Find("#comment-attach-file").HasAttribute("disabled"));

        TaskCompletionSource<IReadOnlyList<OfferedFile>?> taken = new();
        _files.Taken = taken.Task;
        TaskCompletionSource gate = new();
        _files.Gate = gate.Task;
        _files.Answer.AddRange([new SentFile("hero.png", 5, 31), new SentFile("notes.txt", 5, 32)]);
        Task sending = pane.Find("#comment-attach-file").ChangeAsync("hero.png");
        await pane.WaitForAssertionAsync(() => Assert.Single(pane.FindAll("#comment-body-uploads-picked")));
        Assert.True(pane.Find("#comment-attach-file").HasAttribute("disabled"));
        Assert.Empty(pane.FindAll("#comment-body-field [role=alert]"));
        Task posting = pane.Find("#comment-form").SubmitAsync();
        Assert.Empty(Server.CallsTo<ICommentService>(service => service.AddCommentAsync(default!, default)));
        taken.SetResult([new OfferedFile("a", "hero.png", 5), new OfferedFile("b", "notes.txt", 5)]);
        await sending;
        await pane.WaitForAssertionAsync(() => Assert.Equal(2, pane.FindAll("#comment-body-uploads li").Count));
        Assert.False(pane.Find("#comment-attach-file").HasAttribute("disabled"));
        Assert.Empty(Server.CallsTo<ICommentService>(service => service.AddCommentAsync(default!, default)));
        gate.SetResult();
        await posting;

        NewCommentForm added = Assert.Single(AddedComments);
        Assert.Equal("![hero.png](hasana:attachment/31)", added.Body.TrimEnd());
        Assert.Equal([31, 32], added.AttachmentIds);
        Assert.All(_files.Sent, destination => Assert.Contains($"{AttachmentRoutes.COMMENT_PARAMETER}=true", destination.Address));
        Assert.Empty(pane.FindAll("#comment-body-uploads-picked"));
    }

    [Theory]
    [InlineData("en", "Uploading…")]
    [InlineData("ar", "جارٍ الرفع…")]
    public async Task A_comment_posted_while_its_editor_loads_waits_for_the_file_picked_for_it(string code, string uploading)
    {
        UseLanguage(code);
        TaskCompletionSource loading = new();
        IRenderedComponent<TaskPane> pane = ShowPicking(loading.Task);
        _files.Answer.Add(new SentFile("hero.png", 5, 31));

        Task picking = pane.Find("#comment-attach-file").ChangeAsync("hero.png");
        Assert.Equal(uploading, pane.Find("#comment-body-uploads-picked").TextContent.Trim());
        Task posting = pane.Find("#comment-form").SubmitAsync();
        Assert.Empty(Server.CallsTo<ICommentService>(service => service.AddCommentAsync(default!, default)));
        loading.SetResult();
        await picking;
        await posting;

        Assert.Equal([31], Assert.Single(AddedComments).AttachmentIds);
        Assert.Empty(pane.FindAll("#comment-files, #comment-body-uploads-picked"));
    }

    [Fact]
    public async Task A_comment_posted_while_its_editor_loads_stays_when_its_file_cannot_be_sent()
    {
        UseLanguage("en");
        TaskCompletionSource loading = new();
        IRenderedComponent<TaskPane> pane = ShowPicking(loading.Task);
        pane.Find("#comment-body").Input("Look");

        Task picking = pane.Find("#comment-attach-file").ChangeAsync("hero.png");
        Task posting = pane.Find("#comment-form").SubmitAsync();
        loading.SetResult();
        await picking;
        await posting;

        Assert.Contains("hero.png", pane.Find("#comment-body-field [role=alert]").TextContent, StringComparison.Ordinal);
        Assert.Empty(AddedComments);
        Assert.Equal("Look", pane.Find("#comment-body").GetAttribute("value"));
    }

    [Fact]
    public async Task A_file_picked_for_a_comment_whose_editor_never_answers_goes_without_it()
    {
        FakeTimeProvider clock = new(DefaultServerAnswers.POSTED);
        Services.AddSingleton<TimeProvider>(clock);
        IRenderedComponent<TaskPane> pane = ShowPicking(new TaskCompletionSource().Task);
        _files.Taken = Task.FromResult<IReadOnlyList<OfferedFile>?>([new OfferedFile("a", "hero.png", 5)]);
        _files.Answer.Add(new SentFile("hero.png", 5, 31));

        Task picking = pane.Find("#comment-attach-file").ChangeAsync("hero.png");
        Task posting = pane.Find("#comment-form").SubmitAsync();
        clock.Advance(EditorFiles.OFFER_LIMIT);
        await picking;
        await posting;

        Assert.Equal([31], Assert.Single(AddedComments).AttachmentIds);
    }

    [Fact]
    public async Task A_picture_goes_in_a_comment_whose_editor_never_started_and_leaves_the_next_draft_alone()
    {
        FakeTimeProvider clock = new(DefaultServerAnswers.POSTED);
        Services.AddSingleton<TimeProvider>(clock);
        TaskCompletionSource stalled = new();
        (_textAreas.Loading, _textAreas.Putting) = (stalled.Task, stalled.Task);
        IRenderedComponent<TaskPane> pane = ShowPicking(new TaskCompletionSource().Task);
        _files.Taken = Task.FromResult<IReadOnlyList<OfferedFile>?>([new OfferedFile("a", "hero.png", 5)]);
        _files.Answer.Add(new SentFile("hero.png", 5, 31));

        Task picking = pane.Find("#comment-attach-file").ChangeAsync("hero.png");
        Task posting = pane.Find("#comment-form").SubmitAsync();
        clock.Advance(EditorFiles.OFFER_LIMIT);
        await picking;
        await posting.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken);
        stalled.SetResult();

        Assert.Contains("hasana:attachment/31", Assert.Single(AddedComments).Body, StringComparison.Ordinal);
        Assert.Empty(_textAreas.Files);
        Assert.Equal(string.Empty, pane.Find("#comment-body").GetAttribute("value") ?? string.Empty);
    }

    [Theory]
    [InlineData("en", "What you picked was not sent. Check your connection and try again.")]
    [InlineData("ar", "لم يُرسل ما اخترته. تحقق من الاتصال ثم أعد المحاولة.")]
    public async Task A_comment_stays_when_neither_its_editor_nor_the_script_for_picked_files_answers(string code, string told)
    {
        UseLanguage(code);
        FakeTimeProvider clock = new(DefaultServerAnswers.POSTED);
        Services.AddSingleton<TimeProvider>(clock);
        Services.Add(Services.First(service => service.ServiceType == typeof(IBrowserFiles)));
        JSInterop.AddInvocationHandler(new StubModuleLoading("./js/files.js"));
        Task never = new TaskCompletionSource().Task;
        (_textAreas.Loading, _textAreas.Reading, _textAreas.Unflushed) = (never, never, () => never);
        IRenderedComponent<TaskPane> pane = ShowPicking(never);
        pane.Find("#comment-body").Input("Look");

        Task picking = pane.Find("#comment-attach-file").ChangeAsync("hero.png");
        Task posting = pane.Find("#comment-form").SubmitAsync();
        clock.Advance(EditorFiles.OFFER_LIMIT);
        await pane.WaitForAssertionAsync(() => Assert.Contains(JSInterop.Invocations["import"], invocation => "./js/files.js".Equals(invocation.Arguments[0])));
        clock.Advance(IBrowserFiles.LOAD_LIMIT);
        await picking;
        await posting;

        Assert.Equal(told, pane.Find("#comment-body-field [role=alert]").TextContent.Trim());
        Assert.Empty(pane.FindAll("#comment-body-uploads-picked"));
        Assert.Equal("Look", pane.Find("#comment-body").GetAttribute("value"));
        Assert.Empty(AddedComments);
        Assert.False(pane.Find("#comment-attach-file").HasAttribute("disabled"));

        await pane.Find("#comment-form").SubmitAsync();

        Assert.Equal("Look", Assert.Single(AddedComments).Body);
    }

    [Fact]
    public async Task A_comment_stays_when_its_editor_took_the_picked_files_off_and_never_answered()
    {
        UseLanguage("en");
        FakeTimeProvider clock = new(DefaultServerAnswers.POSTED);
        Services.AddSingleton<TimeProvider>(clock);
        IRenderedComponent<TaskPane> pane = ShowPicking(new TaskCompletionSource().Task);
        _files.Taken = Task.FromResult<IReadOnlyList<OfferedFile>?>([]);
        pane.Find("#comment-body").Input("Look");

        Task picking = pane.Find("#comment-attach-file").ChangeAsync("hero.png");
        Task posting = pane.Find("#comment-form").SubmitAsync();
        clock.Advance(EditorFiles.OFFER_LIMIT);
        await picking;
        await posting;

        Assert.Equal("What you picked was not sent. Check your connection and try again.", pane.Find("#comment-body-field [role=alert]").TextContent.Trim());
        Assert.Empty(AddedComments);
    }

    [Theory]
    [InlineData("en", "hero.png was not attached: You can have at most 100 files that are not sent yet, those in your drafts included, together at most 20 times the size limit for one file. Send or remove some of them.")]
    [InlineData("ar", "لم يُرفق hero.png: يمكن أن يكون لديك 100 ملف لم تُرسل بعد على الأكثر، بما فيها ملفات مسوداتك، على ألا يتجاوز مجموع أحجامها 20 ضعف الحد الأقصى لحجم الملف الواحد. أرسل بعضها أو احذفه.")]
    public void A_file_beyond_the_unsent_ones_a_person_may_have_names_the_limit_and_what_to_do(string code, string refused)
    {
        UseLanguage(code);
        _files.Answer.Add(new SentFile("hero.png", 5, Refusal: Refusal.TooManyUnsentFiles));
        Picked(HERO);
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#task-attach-file").Change("hero.png");

        Assert.Equal(refused, pane.Find("#task-uploads [role=alert]").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Drop files to attach them to this task")]
    [InlineData("ar", "أفلت الملفات لإرفاقها بهذه المهمة")]
    public async Task Files_dropped_on_the_pane_go_to_the_task_and_those_dropped_on_the_comment_box_to_the_comment(string code, string hint)
    {
        UseLanguage(code);
        _files.Answer.AddRange([new SentFile("hero.png", 5, 31), new SentFile("notes.txt", 5, 32)]);
        IRenderedComponent<TaskPane> pane = Show();
        Assert.Equal(hint, pane.Find($"#{TaskPane.PANE_ID} > .file-drop-hint").TextContent.Trim());

        await pane.InvokeAsync(() => _files.Drops[TaskPane.PANE_ID]([HERO]));
        await pane.InvokeAsync(() => _files.Drops["comment-box"]([new OfferedFile("b", "notes.txt", 5)]));

        await pane.WaitForAssertionAsync(() => Assert.NotEmpty(pane.FindAll("#comment-file-32")));
        Assert.Empty(pane.FindAll("#comment-file-31"));
        Assert.Equal([false, true], _files.Sent.Select(destination => destination.Address.Contains(AttachmentRoutes.COMMENT_PARAMETER, StringComparison.Ordinal)));
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void A_pane_whose_task_the_person_may_not_change_takes_files_for_the_comment_only()
    {
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = false });

        Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, TASK).AddCascadingValue(DefaultServerAnswers.ADMIN));

        Assert.Equal(["comment-box"], _files.Drops.Keys);
    }

    [Fact]
    public async Task Files_on_their_way_go_on_when_the_pane_closes_and_show_in_the_next_one_of_the_task_only()
    {
        TaskCompletionSource gate = new();
        (_files.Gate, _files.Percent) = (gate.Task, 40);
        _files.Answer.AddRange([new SentFile("hero.png", 5, 31), new SentFile("notes.txt", 5, 32)]);
        Picked(HERO, new OfferedFile("b", "notes.txt", 5));
        IRenderedComponent<TaskPane> closed = Show();
        await closed.Find("#task-attach-file").ChangeAsync("hero.png");
        await DisposeComponentsAsync();
        ITaskUploads uploads = Services.GetRequiredService<ITaskUploads>();

        Assert.True(uploads.IsSending);
        IRenderedComponent<TaskPane> pane = Show();
        Assert.Equal(["40", "0"], pane.FindAll("#task-uploads progress").Select(progress => progress.GetAttribute("value")));
        Assert.Empty(uploads.Of(TASK + 1).Waiting);
        int readBefore = Server.CallsTo<ITaskService>(service => service.GetTaskAsync(0, default)).Count();
        gate.SetResult();

        await pane.WaitForAssertionAsync(() => Assert.Empty(pane.FindAll("#task-uploads li")));
        Assert.Equal(2, _files.Sent.Count);
        Assert.False(uploads.IsSending);
        await pane.WaitForAssertionAsync(() => Assert.True(Server.CallsTo<ITaskService>(service => service.GetTaskAsync(0, default)).Count() > readBefore));
    }

    [Theory]
    [InlineData("en", "hero.png was not attached to Lobby. Open the task to see why.")]
    [InlineData("ar", "لم يُرفق hero.png بالمهمة Lobby. افتح المهمة لمعرفة السبب.")]
    public async Task A_file_that_fails_after_its_pane_closed_is_told_of_at_once_and_in_the_next_pane_until_that_closes(string code, string told)
    {
        UseLanguage(code);
        TaskCompletionSource gate = new();
        _files.Gate = gate.Task;
        List<string> said = new();
        Services.GetRequiredService<IShortcuts>().Said += Hear;
        ITaskUploads uploads = Services.GetRequiredService<ITaskUploads>();
        IRenderedComponent<UploadQuestion> question = Render<UploadQuestion>();

        Task sending = question.InvokeAsync(() => uploads.SendAsync(new UploadTask(TASK, "Lobby"), [HERO]));
        await question.WaitForAssertionAsync(() => Assert.True(question.FindComponent<NavigationLock>().Instance.ConfirmExternalNavigation));
        gate.SetResult();
        await sending;

        await question.WaitForAssertionAsync(() => Assert.False(question.FindComponent<NavigationLock>().Instance.ConfirmExternalNavigation));
        Assert.Equal(told, Assert.Single(said).Replace("\u2068", string.Empty).Replace("\u2069", string.Empty));
        Assert.Single(Show().FindAll("#task-uploads [role=alert]"));
        await DisposeComponentsAsync();
        Assert.Empty(Show().FindAll("#task-uploads [role=alert]"));
        Services.GetRequiredService<IShortcuts>().Said -= Hear;

        void Hear(object? sender, string words) => said.Add(words);
    }

    [Fact]
    public void A_link_typed_without_a_scheme_is_sent_with_https()
    {
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#task-attach-link-url").Change("figma.com/file/abc");
        pane.Find("#task-attach-link-form").Submit();

        Assert.Equal("https://figma.com/file/abc", Assert.Single(Server.Sent<IAttachmentService, NewLinkForm>(service => service.AddLinkAsync(default!, default))).Url);
    }

    [Fact]
    public void A_link_is_checked_before_it_is_sent()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#task-attach-link-url").Change("javascript:alert(1)");
        pane.Find("#task-attach-link-form").Submit();
        Assert.Empty(Server.CallsTo<IAttachmentService>(service => service.AddLinkAsync(default!, default)));
        Assert.Contains("Enter an address that starts with http:// or https://.", pane.Find("#task-attach-link-form").TextContent);

        pane.Find("#task-attach-link-url").Change("https://drive.example/brief");
        pane.Find("#task-attach-link-name").Change("Brief");
        pane.Find("#task-attach-link-form").Submit();
        NewLinkForm sent = Assert.Single(Server.Sent<IAttachmentService, NewLinkForm>(service => service.AddLinkAsync(default!, default)));
        Assert.Equal((TASK, "https://drive.example/brief", "Brief"), (sent.Place.TaskId, sent.Url, sent.Name));
    }

    [Fact]
    public void A_comment_keeps_the_files_and_links_picked_for_it_until_it_is_sent()
    {
        UseLanguage("en");
        _files.Answer.AddRange([new SentFile("hero.png", 5, 31), new SentFile("notes.txt", 5, 32)]);
        _textAreas.Picked.AddRange([new OfferedFile("a", "hero.png", 5), new OfferedFile("b", "notes.txt", 5)]);
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#comment-attach-file").Change("hero.png");
        pane.Find("#drop-comment-file-32").Click();
        pane.Find("#comment-attach-link-url").Change("https://drive.example/brief");
        pane.Find("#comment-attach-link-form").Submit();

        pane.WaitForAssertion(() =>
        {
            Assert.All(_files.Sent, destination => Assert.Contains($"{AttachmentRoutes.COMMENT_PARAMETER}=true", destination.Address));
            Assert.Equal([32], Server.Sent<IAttachmentService, long>(service => service.RemoveAsync(0, default)));
            Assert.Equal(2, pane.FindAll("#comment-files li").Count);
        });
        Assert.Empty(Server.CallsTo<IAttachmentService>(service => service.AddLinkAsync(default!, default)));
        AssertFitsAPhone(pane);

        pane.Find("#comment-form").Submit();

        pane.WaitForAssertion(() =>
        {
            NewCommentForm added = Assert.Single(AddedComments);
            Assert.Equal(("![hero.png](hasana:attachment/31)", "https://drive.example/brief"), (added.Body, Assert.Single(added.Links).Url));
            Assert.Equal([31], added.AttachmentIds);
            Assert.Empty(pane.FindAll("#comment-files"));
        });
    }

    [Fact]
    public void A_file_taken_off_the_comment_being_written_leaves_its_text_too()
    {
        UseLanguage("en");
        _files.Answer.Add(new SentFile("hero.png", 5, 31));
        _textAreas.Picked.Add(new OfferedFile("a", "hero.png", 5));
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#comment-attach-file").Change("hero.png");
        pane.Find("#comment-body").Input("See ![hero.png](hasana:attachment/31)![hero.png](hasana:attachment/31?size=small) and ![x](hasana:attachment/311)");

        pane.Find("#drop-comment-file-31").Click();

        Assert.Equal("See  and ![x](hasana:attachment/311)", pane.Find("#comment-body").GetAttribute("value"));
    }

    [Fact]
    public void A_file_taken_off_leaves_the_text_also_where_its_name_holds_escaped_brackets()
    {
        UseLanguage("en");
        _files.Answer.Add(new SentFile("hero.png", 5, 31));
        _textAreas.Picked.Add(new OfferedFile("a", "hero.png", 5));
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#comment-attach-file").Change("hero.png");
        pane.Find("#comment-body").Input("See ![hero \\[2\\].png](hasana:attachment/31) now");

        pane.Find("#drop-comment-file-31").Click();

        Assert.Equal("See  now", pane.Find("#comment-body").GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", "Approved before the attachments changed", "attached hero.png to the review")]
    [InlineData("ar", "وافق قبل تغيّر المرفقات", "أرفق hero.png بالمراجعة")]
    public void A_round_shows_its_files_and_who_approved_before_they_changed(string code, string stale, string change)
    {
        UseLanguage(code);
        Reviewed(new ReviewerView(HUDA, IsApprovedBeforeChange: true));
        Server.AnswerActivity([.. DefaultServerAnswers.ACTIVITY, new ActivityView(HUDA.AsActor(), DefaultServerAnswers.POSTED, ActivityKind.ReviewAttachmentAdded, null, "hero.png", null)]);

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Contains(stale, pane.Find("#reviewer-5-7").TextContent);
        Assert.Equal("/api/app/attachments/1", pane.Find("#round-files-5 a").GetAttribute("href"));
        Assert.Single(pane.FindAll("#round-attach-5-file"));
        pane.Find("#feed-mode-Reviews").Change("on");
        Assert.Contains(change, pane.Find("#task-feed").TextContent.Replace("⁨", string.Empty).Replace("⁩", string.Empty));
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void A_verdict_says_which_files_it_answers()
    {
        UseLanguage("en");
        Reviewed(new ReviewerView(HUDA));
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#round-attach-5-file").Change("hero.png");
        pane.Find("#verdict-form-5").Submit();

        Assert.EndsWith($"{AttachmentRoutes.DELIVERABLE_PARAMETER}=5&{AttachmentRoutes.ROUND_PARAMETER}=1", Assert.Single(_files.Sent).Address);
        Assert.Equal(3, Assert.Single(Server.Sent<IReviewService, VerdictForm>(service => service.GiveVerdictAsync(default!, default))).Revision);
    }

    [Theory]
    [InlineData("en", "This round no longer takes links. You can attach it to the task instead.", "Attach to the task")]
    [InlineData("ar", "لم تعد هذه الجولة تقبل روابط. يمكنك إرفاقه بالمهمة بدلًا من ذلك.", "إرفاق بالمهمة")]
    public async Task A_link_being_attached_stays_open_when_its_round_ends_and_can_go_to_the_task(string code, string ended, string attach)
    {
        UseLanguage(code);
        Reviewed(new ReviewerView(HUDA));
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#round-attach-5-link-url").Change("https://drive.example/brief");

        await EndRoundAsync(pane);

        Assert.Equal("https://drive.example/brief", pane.Find("#round-attach-5-link-url").GetAttribute("value"));
        Assert.Equal(ended, pane.Find("#round-attach-5-link-ended").TextContent);
        IElement form = pane.FindAll("form").Single(shown => shown.QuerySelector("#round-attach-5-link-url") is not null);
        Assert.Equal(attach, form.QuerySelector("button[type=submit]")!.TextContent.Trim());
        AssertFitsAPhone(pane);
        await form.SubmitAsync();

        NewLinkForm sent = Assert.Single(Server.Sent<IAttachmentService, NewLinkForm>(service => service.AddLinkAsync(default!, default)));
        Assert.Equal((TASK, null, "https://drive.example/brief"), (sent.Place.TaskId, sent.Place.DeliverableId, sent.Url));
    }

    [Theory]
    [InlineData("en", "This round no longer takes files. You can attach what you picked to the task instead.")]
    [InlineData("ar", "لم تعد هذه الجولة تقبل ملفات. يمكنك إرفاق ما اخترته بالمهمة بدلًا من ذلك.")]
    public async Task Files_picked_as_the_round_ends_wait_for_the_person_to_send_them_to_the_task(string code, string ended)
    {
        UseLanguage(code);
        Reviewed(new ReviewerView(HUDA));
        IRenderedComponent<TaskPane> pane = Show();
        await EndRoundAsync(pane);

        pane.Find("#round-attach-5-file").Change("hero.png");

        Assert.Empty(_files.Sent);
        Assert.Equal(ended, pane.Find("#round-attach-5-ended").TextContent);
        AssertFitsAPhone(pane);
        pane.Find("#round-attach-5-instead").Click();
        Assert.DoesNotContain(AttachmentRoutes.DELIVERABLE_PARAMETER, Assert.Single(_files.Sent).Address, StringComparison.Ordinal);
        Assert.Empty(pane.FindAll("#round-attach-5-ended"));
    }

    [Fact]
    public async Task Files_held_for_the_task_go_there_though_the_round_takes_files_again_which_newly_picked_ones_go_to()
    {
        UseLanguage("en");
        Reviewed(new ReviewerView(HUDA));
        IRenderedComponent<TaskPane> pane = Show();
        await EndRoundAsync(pane);
        pane.Find("#round-attach-5-file").Change("hero.png");
        await TakeFilesAgainAsync();

        pane.Find("#round-attach-5-instead").Click();
        Assert.DoesNotContain(AttachmentRoutes.DELIVERABLE_PARAMETER, Assert.Single(_files.Sent).Address, StringComparison.Ordinal);

        await EndRoundAsync(pane);
        pane.Find("#round-attach-5-file").Change("hero.png");
        await TakeFilesAgainAsync();
        pane.Find("#round-attach-5-file").Change("lobby.png");

        Assert.Contains(AttachmentRoutes.DELIVERABLE_PARAMETER, _files.Sent[^1].Address, StringComparison.Ordinal);
        Assert.Empty(pane.FindAll("#round-attach-5-ended"));

        Task TakeFilesAgainAsync()
        {
            Reviewed(new ReviewerView(HUDA));
            return pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));
        }
    }

    /// <summary>Has the round that waits approved elsewhere, which takes no more attachments.</summary>
    private async Task EndRoundAsync(IRenderedComponent<TaskPane> pane)
    {
        DeliverableView approved = new(5, string.Empty, false, ApprovalRule.All, ReviewOutcome.Approved, false, 1, 1, [new ReviewerView(HUDA)], [], [new ReviewRoundView(1, HUDA, DefaultServerAnswers.POSTED, [], [], 3)]);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Review = new WorkReviewView(ReviewOutcome.Approved, false, [approved]) });
        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));
    }

    private static AttachmentView File(long id, (string Name, bool HasSmallCopy) file) => new(id, file.Name, null, 2048, file.HasSmallCopy, HUDA, DefaultServerAnswers.POSTED, true);

    private static AttachmentView Link(long id, (string Name, string Url) link) => new(id, link.Name, link.Url, 0, false, HUDA, DefaultServerAnswers.POSTED, true);

    private void Attached(params AttachmentView[] attachments) =>
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Attachments = attachments });

    private void Reviewed(ReviewerView reviewer)
    {
        ReviewRoundView round = new(1, HUDA, DefaultServerAnswers.POSTED, [], [File(1, ("hero.png", true))], 3);
        DeliverableView deliverable = new(5, string.Empty, false, ApprovalRule.All, ReviewOutcome.Pending, false, 0, 1, [reviewer], [HUDA], [round], CanAnswer: true, CanAttach: true);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Review = new WorkReviewView(ReviewOutcome.Pending, false, [deliverable]) });
    }

    /// <summary>Shows a pane where hero.png is picked next for the comment, whose editor takes it once <paramref name="loading" /> ends.</summary>
    private IRenderedComponent<TaskPane> ShowPicking(Task loading)
    {
        _textAreas.Offering = loading;
        _textAreas.Picked.Add(new OfferedFile("a", "hero.png", 5));
        return Show();
    }

    /// <summary>Has the person pick <paramref name="files" /> next beside the task's attachments.</summary>
    private void Picked(params OfferedFile[] files) => _files.Taken = Task.FromResult<IReadOnlyList<OfferedFile>?>(files);

    private IRenderedComponent<TaskPane> Show() => WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, TASK).AddCascadingValue(DefaultServerAnswers.ADMIN)));

    private static string Blocked(ScanState scan) => $"{BlockedFileMarkup.OpeningTagOf(scan, true)}hero.png{BlockedFileMarkup.CLOSING_TAG}";
}
