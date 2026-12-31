using Bunit;
using Hasana.Application.Attachments;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Attachments;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Viewing;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class AttachmentViewerTests : LocalisedContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;
    private const long PROJECT = 1;
    private const long MEGABYTE = 1024 * 1024;

    private static readonly PersonSummary HUDA = new(7, "Huda Karim", "huda@alnoor.example");

    private readonly StubBrowserViewer _browser = new();
    private readonly StubChangeFeed _changes = new();
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);

    public AttachmentViewerTests()
    {
        Services.AddSingleton<IBrowserViewer>(_browser);
        Services.AddSingleton<IChangeFeed>(_changes);
        Services.AddSingleton<TimeProvider>(_clock);
    }

    [Theory]
    [InlineData("en", "2 of 3", "Download", "Copy link to this file", "Previous file", "Next file", "Close")]
    [InlineData("ar", "2 من 3", "تنزيل", "نسخ رابط هذا الملف", "الملف السابق", "الملف التالي", "إغلاق")]
    public async Task An_open_file_shows_its_facts_its_place_and_what_can_be_done(string code, string place, string download, string copy, string previous, string next, string close)
    {
        UseLanguage(code);
        Run(File(1, "a.png"), File(2, "hero.png"), File(3, "c.png"));

        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(2);

        Assert.True(_browser.IsShown);
        Assert.Equal("hero.png", viewer.Find("#viewer-name").TextContent.Trim());
        Assert.Contains("2 KB", viewer.Find(".viewer-facts").TextContent);
        Assert.Contains("Huda Karim", viewer.Find(".viewer-facts").TextContent);
        Assert.Single(viewer.FindAll(".viewer-facts time"));
        Assert.Equal(place, viewer.Find("#viewer-place").TextContent);
        Assert.Equal((download, "/api/app/attachments/2?download=true"), (viewer.Find("#viewer-download").GetAttribute("aria-label"), viewer.Find("#viewer-download").GetAttribute("href")));
        Assert.Equal([copy, close, previous, next], new[] { "copy-link", "close", "previous", "next" }.Select(id => viewer.Find($"#viewer-{id}").GetAttribute("aria-label")));
        AssertFitsAPhone(viewer);
    }

    [Theory]
    [InlineData("hero.png", "img.viewer-picture:not(.is-drawing)")]
    [InlineData("drawing.svg", "img.viewer-picture.is-drawing")]
    [InlineData("take.mp4", "video.viewer-video")]
    [InlineData("theme.mp3", "audio.viewer-audio")]
    public async Task Pictures_drawings_video_and_audio_show_in_the_browsers_own_element_and_do_not_start(string name, string selector)
    {
        UseLanguage("en");
        Run(File(1, name));

        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(1);

        AngleSharp.Dom.IElement shown = viewer.Find(selector);
        Assert.Equal("/api/app/attachments/1", shown.GetAttribute("src"));
        Assert.False(shown.HasAttribute("autoplay"));
        Assert.Empty(viewer.FindAll("iframe, object, embed, #viewer-card"));
    }

    [Fact]
    public async Task Moving_goes_through_the_run_and_stops_at_its_ends()
    {
        UseLanguage("en");
        Run(File(1, "a.png"), File(2, "notes.docx"), File(3, "brief.pdf"));
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(1);
        Assert.Empty(viewer.FindAll("#viewer-previous"));

        viewer.Find("#viewer-next").Click();
        Assert.Equal("notes.docx", viewer.Find("#viewer-card .viewer-card-name").TextContent);
        Assert.Contains("Huda Karim", viewer.Find("#viewer-card").TextContent);
        Assert.Equal("/api/app/attachments/2?download=true", viewer.Find("#viewer-card-download").GetAttribute("href"));
        Assert.Empty(viewer.FindAll("#viewer-new-tab"));

        await viewer.InvokeAsync(() => _browser.Actions.Move(1));
        Assert.Equal("3 of 3", viewer.Find("#viewer-place").TextContent);
        Assert.Equal(("/api/app/attachments/3", "_blank"), (viewer.Find("#viewer-new-tab").GetAttribute("href"), viewer.Find("#viewer-new-tab").GetAttribute("target")));
        Assert.Empty(viewer.FindAll("#viewer-next"));

        await viewer.InvokeAsync(() => _browser.Actions.Move(1));
        Assert.Equal("3 of 3", viewer.Find("#viewer-place").TextContent);
    }

    [Theory]
    [InlineData("en", ScanState.Scanning, "Scanning for malware")]
    [InlineData("ar", ScanState.Infected, "محظور: وُجد برنامج ضار")]
    public async Task A_file_that_is_not_ready_shows_its_name_and_state_only(string code, ScanState scan, string state)
    {
        UseLanguage(code);
        Run(File(1, "a.png"), File(2, "hero.png") with { Scan = scan });
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(1);

        viewer.Find("#viewer-next").Click();

        Assert.Equal($"hero.png{state}", viewer.Find("#viewer-card").TextContent.ReplaceLineEndings(string.Empty).Replace("  ", string.Empty).Trim());
        Assert.Empty(viewer.FindAll("a, #viewer-copy-link, time, img"));
    }

    [Fact]
    public async Task A_scanned_file_opens_by_itself_once_it_is_clean()
    {
        UseLanguage("en");
        Run(File(1, "hero.png") with { Scan = ScanState.Scanning });
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(1);
        Assert.Empty(viewer.FindAll("img"));

        Run(File(1, "hero.png"));
        await ChangeAsync(viewer);

        Assert.Equal("/api/app/attachments/1", viewer.Find("img").GetAttribute("src"));
    }

    [Theory]
    [InlineData(7, true)]
    [InlineData(8, false)]
    public async Task The_picture_of_a_form_or_template_is_watched_only_by_whoever_added_it(long reader, bool isWatched)
    {
        Answer(new AttachmentRun([File(1, "hero.png")], null, null, null, false));
        IRenderedComponent<AttachmentViewer> viewer = Render<AttachmentViewer>(parameters => parameters.Add(shown => shown.Me, new SignedInPerson(reader, "Reader", false, true)));

        await viewer.InvokeAsync(() => _browser.Actions.Open(1));

        Assert.Single(viewer.FindAll("img.viewer-picture"));
        Assert.Equal(isWatched ? [new LiveItem(LiveItemKind.Drafts, reader)] : [], _changes.Watching);
    }

    [Theory]
    [InlineData("en", false, false, "This file could not be loaded. Close it and try again.")]
    [InlineData("en", false, true, "This file could not be loaded. Close it and try again.")]
    [InlineData("en", true, false, "This file could not be loaded. Close it and try again.")]
    [InlineData("ar", true, true, "تعذّر تحميل هذا الملف. أغلقه وحاول مرة أخرى.")]
    public async Task A_read_that_fails_or_never_answers_says_so_from_a_click_and_from_a_link(string code, bool isFromLink, bool isHanging, string reason)
    {
        UseLanguage(code);
        if (isHanging)
            Server.Hold<IAttachmentService, AttachmentRun>(service => service.GetRunAsync(0, default));
        else
            Unreached();

        IRenderedComponent<AttachmentViewer> viewer = isFromLink ? OpenFromLink(1) : Render<AttachmentViewer>();
        Task opening = isFromLink ? Task.CompletedTask : viewer.InvokeAsync(() => _browser.Actions.Open(1));
        if (isHanging)
        {
            viewer.WaitForAssertion(() => Assert.Single(viewer.FindAll("[role=status].loading")));
            _clock.Advance(AttachmentViewer.READ_LIMIT);
        }

        await opening;
        viewer.WaitForAssertion(() => Assert.Equal(reason, viewer.Find("#viewer-reason").TextContent));
        Assert.Empty(viewer.FindAll(".loading"));
    }

    [Theory]
    [InlineData(ScanState.Ready)]
    [InlineData(ScanState.Scanning)]
    public async Task A_file_out_of_reach_shows_once_it_is_read_again(ScanState scan)
    {
        UseLanguage("en");
        Run(File(1, "a.png"), File(2, "hero.png") with { Scan = scan });
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(1);
        Unreached();
        viewer.Find("#viewer-next").Click();
        await viewer.InvokeAsync(() => _browser.Actions.Fail(2));
        Assert.Equal("This file could not be loaded. Close it and try again.", viewer.Find("#viewer-reason").TextContent);

        Run(File(1, "a.png"), File(2, "hero.png"));
        await ChangeAsync(viewer);

        Assert.Equal("/api/app/attachments/2", viewer.Find("img").GetAttribute("src"));
        Assert.Empty(viewer.FindAll("#viewer-card"));
    }

    [Fact]
    public async Task A_file_removed_while_it_shows_stays_until_the_next_load_and_the_rest_can_still_be_opened()
    {
        UseLanguage("en");
        Run(File(1, "a.png"), File(2, "take.mp4"));
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(2);

        Gone();
        await ChangeAsync(viewer);
        Assert.Single(viewer.FindAll("video"));

        await viewer.InvokeAsync(() => _browser.Actions.Fail(2));
        Assert.Equal("This file is no longer available.", viewer.Find("#viewer-reason").TextContent);
        Assert.Empty(viewer.FindAll("video, #viewer-download, #viewer-card-download, #viewer-copy-link"));

        Run(File(1, "a.png"));
        viewer.Find("#viewer-previous").Click();
        Assert.Equal("1 of 1", viewer.Find("#viewer-place").TextContent);
    }

    [Theory]
    [InlineData("en", "hero.png", "Your browser could not show this picture. Download it to see it.")]
    [InlineData("en", "clip.mov", "Your browser could not play this file. Download it to play it.")]
    [InlineData("ar", "clip.mov", "تعذّر على متصفحك تشغيل هذا الملف. نزّله لتشغّله.")]
    public async Task A_file_the_browser_cannot_show_says_so_and_can_be_downloaded(string code, string name, string reason)
    {
        UseLanguage(code);
        Run(File(1, name));
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(1);

        await viewer.InvokeAsync(() => _browser.Actions.Fail(1));

        Assert.Equal(reason, viewer.Find("#viewer-reason").TextContent);
        Assert.Single(viewer.FindAll("#viewer-card-download"));
        Assert.Empty(viewer.FindAll("img, video"));
    }

    [Theory]
    [InlineData("en", "This picture is 26 MB, so it may take a while to show.", "Show anyway")]
    [InlineData("ar", "حجم هذه الصورة 26 MB، وقد يستغرق عرضها بعض الوقت.", "عرض على أي حال")]
    public async Task A_picture_over_25_MB_waits_to_be_asked_for(string code, string reason, string show)
    {
        UseLanguage(code);
        Run(File(1, "huge.png") with { Size = 26 * MEGABYTE }, File(2, "limit.png") with { Size = 25 * MEGABYTE });
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(1);
        Assert.Equal(reason, viewer.Find("#viewer-reason").TextContent.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty));
        Assert.Empty(viewer.FindAll("img"));
        Assert.Equal(show, viewer.Find("#viewer-show-anyway").TextContent.Trim());

        viewer.Find("#viewer-show-anyway").Click();
        Assert.Single(viewer.FindAll("img"));

        viewer.Find("#viewer-next").Click();
        Assert.Equal("/api/app/attachments/2", viewer.Find("img").GetAttribute("src"));
    }

    [Fact]
    public async Task The_link_leads_to_what_holds_the_file_and_an_unposted_file_and_one_of_a_Private_note_have_none()
    {
        UseLanguage("en");
        AttachmentView file = File(5, "hero.png");
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(5);

        foreach ((AttachmentRun run, string address) in new[]
                 {
                     (new AttachmentRun([file], TASK, null, null, false), $"http://localhost/?task={TASK}&file=5"),
                     (new AttachmentRun([file], null, PROJECT, null, false), "http://localhost/projects/1?view=overview&file=5"),
                     (new AttachmentRun([file], null, PROJECT, 3, false), "http://localhost/projects/1?view=decisions&file=5"),
                 })
        {
            Answer(run);
            await viewer.InvokeAsync(() => _browser.Actions.Open(5));
            Assert.Equal(address, viewer.FindComponent<CopyButton>().Instance.Content);
        }

        foreach (AttachmentRun run in new[] { new AttachmentRun([file], TASK, null, null, true), new AttachmentRun([file], null, null, null, false, 7) })
        {
            Answer(run);
            await viewer.InvokeAsync(() => _browser.Actions.Open(5));
            Assert.Empty(viewer.FindAll("#viewer-copy-link"));
            Assert.Single(viewer.FindAll("#viewer-download"));
        }
    }

    [Fact]
    public async Task A_picture_of_a_goal_shows_once_its_scan_ends()
    {
        AttachmentRun run = new([File(5, "hero.png") with { Scan = ScanState.Scanning }], null, null, null, false, GoalId: 9);
        Answer(run);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(5);
        Assert.Empty(viewer.FindAll("img, #viewer-copy-link"));
        Answer(run with { Files = [File(5, "hero.png")] });

        await viewer.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Goal, 9)));

        Assert.Single(viewer.FindAll("img"));
    }

    [Fact]
    public async Task Closing_forgets_the_file_so_that_nothing_goes_on_playing()
    {
        UseLanguage("en");
        Run(File(1, "take.mp4"));
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(1);

        Assert.Equal("Close (Esc)", viewer.Find("#viewer-close").GetAttribute("title"));
        Assert.Equal("Escape", viewer.Find("#viewer-close").GetAttribute("aria-keyshortcuts"));
        viewer.Find("#viewer-close").Click();

        Assert.False(_browser.IsShown);
        Assert.Empty(viewer.FindAll("video, header"));
    }

    [Fact]
    public void A_link_to_a_file_opens_it_over_its_task_and_a_removed_one_says_so()
    {
        UseLanguage("en");
        Run(File(1, "a.png"), File(2, "hero.png"));
        IRenderedComponent<AttachmentViewer> viewer = Render<AttachmentViewer>();
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        navigation.NavigateTo($"{Home.PathOf(TASK)}&{ViewerAddress.FILE_QUERY}=2");
        ShowPane();

        Assert.Equal("hero.png", viewer.Find("#viewer-name").TextContent.Trim());
        Assert.EndsWith(Home.PathOf(TASK), navigation.Uri);

        Gone();
        navigation.NavigateTo($"{Home.PathOf(TASK)}&{ViewerAddress.FILE_QUERY}=3");
        ShowPane();
        viewer.WaitForAssertion(() => Assert.Equal("This file is no longer available.", viewer.Find("#viewer-reason").TextContent));
    }

    [Fact]
    public async Task Another_page_closes_it_and_word_of_the_address_it_opened_at_does_not()
    {
        UseLanguage("en");
        Run(File(1, "a.png"));
        await OpenAsync(1);
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        navigation.NavigateTo(navigation.Uri, replace: true);
        Assert.True(_browser.IsShown);

        navigation.NavigateTo("/teams");
        Assert.False(_browser.IsShown);
    }

    [Fact]
    public void A_link_to_a_file_of_a_task_out_of_reach_shows_only_what_the_task_shows()
    {
        UseLanguage("en");
        Run(File(2, "hero.png"));
        Server.Refuse<ITaskService>(service => service.GetTaskAsync(0, default), Refusal.UnknownTask);
        IRenderedComponent<AttachmentViewer> viewer = Render<AttachmentViewer>();
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        navigation.NavigateTo($"{Home.PathOf(TASK)}&{ViewerAddress.FILE_QUERY}=2");
        ShowPane();

        Assert.False(_browser.IsShown);
        Assert.Empty(viewer.FindAll("header"));
        Assert.EndsWith(Home.PathOf(TASK), navigation.Uri);
    }

    private static AttachmentView File(long id, string name) => new(id, name, null, 2048, false, HUDA, DefaultServerAnswers.POSTED);

    private void Run(params AttachmentView[] files) => Answer(new AttachmentRun(files, TASK, null, null, false));

    private void Answer(AttachmentRun run) => Server.Answer<IAttachmentService, AttachmentRun>(service => service.GetRunAsync(0, default), run);

    private void Gone() => Server.Refuse<IAttachmentService>(service => service.GetRunAsync(0, default), Refusal.UnknownAttachment);

    private void Unreached() => Server.Fault<IAttachmentService, AttachmentRun>(service => service.GetRunAsync(0, default), new HttpRequestException());

    private Task ChangeAsync(IRenderedComponent<AttachmentViewer> viewer) => viewer.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));

    private void ShowPane() => Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, TASK).AddCascadingValue(DefaultServerAnswers.ADMIN));

    /// <summary>The viewer after the address of the task with the file with <paramref name="attachmentId" /> was opened.</summary>
    private IRenderedComponent<AttachmentViewer> OpenFromLink(long attachmentId)
    {
        IRenderedComponent<AttachmentViewer> viewer = Render<AttachmentViewer>();
        Services.GetRequiredService<NavigationManager>().NavigateTo($"{Home.PathOf(TASK)}&{ViewerAddress.FILE_QUERY}={attachmentId}");
        ShowPane();
        return viewer;
    }

    /// <summary>The viewer after a click on the link of the file with <paramref name="attachmentId" />.</summary>
    private async Task<IRenderedComponent<AttachmentViewer>> OpenAsync(long attachmentId)
    {
        IRenderedComponent<AttachmentViewer> viewer = Render<AttachmentViewer>();
        await viewer.InvokeAsync(() => _browser.Actions.Open(attachmentId));
        return viewer;
    }
}
