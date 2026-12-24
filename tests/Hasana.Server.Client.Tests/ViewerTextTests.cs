using Bunit;
using Hasana.Application.Attachments;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>Files of text in the Attachment viewer.</summary>
public sealed class ViewerTextTests : LocalisedContextBase
{
    private const string LINES = "<div class=\"text-lines is-code\" dir=\"ltr\"><div data-line=\"1\"><span>int a;</span></div></div>";

    private static readonly AttachmentText CODE = new(AttachmentTextState.Shown, LINES, Source: "int a;");

    private readonly StubBrowserViewer _browser = new();
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);

    public ViewerTextTests()
    {
        Services.AddSingleton<IBrowserViewer>(_browser);
        Services.AddSingleton<TimeProvider>(_clock);
    }

    [Theory]
    [InlineData("en", "Copy all")]
    [InlineData("ar", "نسخ الكل")]
    public async Task Code_shows_its_lines_and_can_be_copied_whole(string code, string copy)
    {
        UseLanguage(code);
        Text(CODE);

        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync("main.cs");

        Assert.Equal("int a;", viewer.Find("#viewer-text [data-line='1']").TextContent);
        Assert.Equal(copy, viewer.Find("#viewer-copy-all").TextContent.Trim());
        Assert.Equal("int a;", viewer.FindComponents<CopyButton>().Single(button => button.Instance.Id == "viewer-copy-all").Instance.Content);
        Assert.Empty(viewer.FindAll("#viewer-card, #viewer-text-view"));
        AssertFitsAPhone(viewer);
    }

    [Theory]
    [InlineData("en", "Formatted", "Source")]
    [InlineData("ar", "منسّق", "المصدر")]
    public async Task Markdown_shows_formatted_and_switches_to_its_source(string code, string formatted, string source)
    {
        UseLanguage(code);
        Text(CODE with { RichTextHtml = "<h1>Plan</h1>" });

        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync("README.md");

        Assert.Equal([formatted, source], viewer.FindAll("#viewer-text-view input").Select(view => view.GetAttribute("aria-label")));
        Assert.Equal("Plan", viewer.Find("#viewer-text h1").TextContent);
        Assert.Empty(viewer.FindAll("[data-line]"));

        viewer.Find("#viewer-text-view-Source").Change(true);
        Assert.Single(viewer.FindAll("[data-line]"));
        Assert.Empty(viewer.FindAll("h1"));

        viewer.Find("#viewer-text-view-Formatted").Change(true);
        Assert.Single(viewer.FindAll("h1"));
    }

    [Fact]
    public async Task A_table_shows_without_Copy_all()
    {
        UseLanguage("en");
        Text(new AttachmentText(AttachmentTextState.Shown, "<table class=\"text-table\"></table>"));

        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync("scores.csv");

        Assert.Single(viewer.FindAll("#viewer-text .text-table"));
        Assert.Empty(viewer.FindAll("#viewer-copy-all"));
    }

    [Theory]
    [InlineData("en", "slow.csv", AttachmentTextState.TimedOut, "This file could not be loaded. Close it and try again.")]
    [InlineData("ar", "slow.csv", AttachmentTextState.TimedOut, "تعذّر تحميل هذا الملف. أغلقه وحاول مرة أخرى.")]
    [InlineData("en", "a.txt", AttachmentTextState.TooLarge, "This file is too long to show here. Download it to read it.")]
    [InlineData("ar", "a.md", AttachmentTextState.TooLarge, "هذا الملف أطول من أن يُعرض هنا. نزّله لتقرأه.")]
    [InlineData("en", "a.csv", AttachmentTextState.TooLarge, "This table is too large to show here. Download it to see it.")]
    [InlineData("ar", "a.tsv", AttachmentTextState.TooLarge, "هذا الجدول أكبر من أن يُعرض هنا. نزّله لتراه.")]
    [InlineData("en", "a.csv", AttachmentTextState.Empty, "This file is empty.")]
    [InlineData("ar", "a.csv", AttachmentTextState.Empty, "هذا الملف فارغ.")]
    [InlineData("en", "a.ts", AttachmentTextState.Unreadable, "This file does not hold text that can be shown. Download it to open it.")]
    [InlineData("ar", "a.ts", AttachmentTextState.Unreadable, "لا يحتوي هذا الملف على نص يمكن عرضه. نزّله لتفتحه.")]
    public async Task A_file_whose_text_does_not_show_is_a_card_that_says_why(string code, string name, AttachmentTextState state, string reason)
    {
        UseLanguage(code);
        Text(new AttachmentText(state));

        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(name);

        AssertCard(viewer, reason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Text_that_cannot_be_read_or_never_comes_says_so(bool isHanging)
    {
        UseLanguage("en");
        if (isHanging)
            Server.Hold<IAttachmentTextService, AttachmentText>(service => service.GetTextAsync(0, default));
        else
            Server.Fault<IAttachmentTextService, AttachmentText>(service => service.GetTextAsync(0, default), new HttpRequestException());

        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync("notes.txt");
        if (isHanging)
        {
            Assert.Single(viewer.FindAll("[role=status].loading"));
            _clock.Advance(ViewerText.READ_LIMIT);
        }

        viewer.WaitForAssertion(() => AssertCard(viewer, "This file could not be loaded. Close it and try again."));
    }

    [Fact]
    public async Task A_file_removed_meanwhile_says_it_is_gone()
    {
        UseLanguage("en");
        Text(CODE);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync("a.cs", "b.cs");
        Server.Refuse<IAttachmentTextService>(service => service.GetTextAsync(0, default), Refusal.UnknownAttachment);
        viewer.Find("#viewer-next").Click();
        AssertCard(viewer, "This file could not be loaded. Close it and try again.");

        viewer.Find("#viewer-previous").Click();
        Server.Refuse<IAttachmentService>(service => service.GetRunAsync(0, default), Refusal.UnknownAttachment);
        viewer.Find("#viewer-next").Click();

        Assert.Equal("This file is no longer available.", viewer.Find("#viewer-reason").TextContent);
        Assert.Empty(viewer.FindAll("#viewer-card-download"));
    }

    private static void AssertCard(IRenderedComponent<AttachmentViewer> viewer, string reason)
    {
        Assert.Equal(reason, viewer.Find("#viewer-reason").TextContent);
        Assert.Single(viewer.FindAll("#viewer-card-download"));
        Assert.Empty(viewer.FindAll("#viewer-text, .loading"));
    }

    private void Text(AttachmentText text) => Server.Answer<IAttachmentTextService, AttachmentText>(service => service.GetTextAsync(0, default), text);

    /// <summary>The viewer with the first of the files with <paramref name="names" /> open.</summary>
    private async Task<IRenderedComponent<AttachmentViewer>> OpenAsync(params string[] names)
    {
        PersonSummary huda = new(7, "Huda Karim", "huda@alnoor.example");
        AttachmentView[] files = names.Select((name, index) => new AttachmentView(index + 1, name, null, 2048, false, huda, DefaultServerAnswers.POSTED)).ToArray();
        Server.Answer<IAttachmentService, AttachmentRun>(service => service.GetRunAsync(0, default), new AttachmentRun(files, DefaultServerAnswers.SETUP_TASK, null, null, false));
        IRenderedComponent<AttachmentViewer> viewer = Render<AttachmentViewer>();
        await viewer.InvokeAsync(() => _browser.Actions.Open(1));
        return viewer;
    }
}
