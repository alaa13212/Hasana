using Bunit;
using Hasana.Application.Comments;
using Hasana.Domain.Attachments;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class RichTextFieldTests : LocalisedContextBase
{
    private const string COMMENT = "#comment-body";
    private const string DESCRIPTION = "#task-description";

    private readonly StubBrowserTextArea _textArea = new();

    public RichTextFieldTests() => Services.AddSingleton<IBrowserTextArea>(_textArea);

    [Theory]
    [InlineData("en", "Heading 1", "Link", "Code block", "Divider")]
    [InlineData("ar", "عنوان 1", "رابط", "كتلة شيفرة", "خط فاصل")]
    public async Task Every_format_is_a_named_button_of_the_bar_in_the_row_of_the_texts_heading(string code, string heading, string link, string codeBlock, string divider)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show();
        await pane.EditDescriptionAsync();

        Assert.Equal(Enum.GetValues<EditorFormat>().Length + 2, pane.FindAll($"{DESCRIPTION}-field > .editor-head .editor-toolbar button").Count);
        Assert.Equal(heading, pane.Find(ButtonOf(DESCRIPTION, "heading1")).GetAttribute("aria-label"));
        Assert.Equal(link, pane.Find(ButtonOf(DESCRIPTION, "link")).GetAttribute("aria-label"));
        Assert.Equal(codeBlock, pane.Find(ButtonOf(DESCRIPTION, "codeBlock")).GetAttribute("aria-label"));
        Assert.Equal(divider, pane.Find(ButtonOf(DESCRIPTION, "divider")).GetAttribute("aria-label"));
        Assert.Equal($"{DESCRIPTION[1..]}-label", pane.Find(DESCRIPTION).GetAttribute("aria-labelledby"));
        AssertFitsAPhone(pane);
    }

    [Fact]
    public async Task A_text_that_leaves_the_page_while_its_editor_starts_ends_quietly()
    {
        TaskCompletionSource loaded = new();
        _textArea.Loading = loaded.Task;
        Services.AddSingleton<IBrowserDocument>(new StubBrowserDocument());
        Show();

        await DisposeComponentsAsync();
        await Renderer.Dispatcher.InvokeAsync(loaded.SetResult);
        await Renderer.Dispatcher.InvokeAsync(() => { });

        Assert.False(Renderer.UnhandledException.IsCompleted);
    }

    [Fact]
    public void The_bar_of_a_comment_stands_under_its_text()
    {
        IRenderedComponent<TaskPane> pane = Show();

        Assert.NotNull(pane.Find($"{COMMENT}-field > .editor-head + * + .editor-bar"));
    }

    [Theory]
    [InlineData("en", "Language of code block {0}", "No language")]
    [InlineData("ar", "لغة كتلة الشيفرة {0}", "بلا لغة")]
    public async Task The_editor_starts_with_its_words_its_pictures_and_the_keys_that_send_a_comment_but_no_description(string code, string language, string noLanguage)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show();
        await pane.EditDescriptionAsync();

        EditorSettings comment = Assert.Single(_textArea.Started, settings => settings.ToolbarId == $"{COMMENT[1..]}-toolbar");
        EditorSettings description = Assert.Single(_textArea.Started, settings => settings.ToolbarId == $"{DESCRIPTION[1..]}-toolbar");
        Assert.True(comment.IsSentByKeys);
        Assert.False(description.IsSentByKeys);
        Assert.Equal((language, noLanguage, "/api/v1/attachments/"), (comment.CodeLanguage, comment.NoLanguage, comment.FilePath));
        Assert.Contains(".png", comment.PictureEndings);
        Assert.DoesNotContain(".pdf", comment.PictureEndings);
        Assert.Equal(["small", "medium", "full"], comment.PictureSizes);
        Assert.Equal("medium", comment.DefaultPictureSize);
        Assert.Equal(["person", "task", "team", "project", "portfolio", "attachment"], comment.MentionKinds);
        Assert.Equal(["https", "http", "mailto"], comment.LinkSchemes);
    }

    [Theory]
    [InlineData("en", PlainTextReason.Unavailable, "The formatted editor did not load, so you are writing in Markdown.")]
    [InlineData("en", PlainTextReason.WouldLoseText, "The formatted editor would lose part of this text, so you are writing in Markdown.")]
    [InlineData("ar", PlainTextReason.Unavailable, "تعذّر تحميل المحرّر المنسّق، لذا تكتب الآن بصيغة Markdown.")]
    [InlineData("ar", PlainTextReason.WouldLoseText, "سيُفقد المحرّر المنسّق جزءًا من هذا النص، لذا تكتب الآن بصيغة Markdown.")]
    public async Task A_line_says_why_the_plain_text_box_shows_until_the_editor_does(string code, PlainTextReason reason, string words)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show();
        Assert.Empty(pane.FindAll($"{COMMENT}-plain"));

        await _textArea.Started[0].Explain(reason);

        Assert.Equal(words, pane.Find($"{COMMENT}-plain").TextContent);
        Assert.Equal("status", pane.Find($"{COMMENT}-plain").GetAttribute("role"));

        await _textArea.Started[0].Explain(null);

        Assert.Empty(pane.FindAll($"{COMMENT}-plain"));
    }

    [Theory]
    [InlineData("en", "Words", "Address", "Set link")]
    [InlineData("ar", "الكلمات", "العنوان على الويب", "ضبط الرابط")]
    public void The_link_button_asks_for_the_address_of_the_selected_words(string code, string words, string address, string set)
    {
        UseLanguage(code);
        _textArea.Link = new LinkText("our site", string.Empty);
        _textArea.Answer = "[our site](https://example.com)";
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find(ButtonOf(COMMENT, "link")).Click();

        Assert.Equal([words, address], pane.FindAll($"{COMMENT}-link label").Select(label => label.TextContent));
        Assert.Equal("our site", pane.Find($"{COMMENT}-link-words").GetAttribute("value"));
        Assert.Equal(set, pane.Find($"{COMMENT}-link-set").TextContent.Trim());
        Assert.True(pane.Find($"{COMMENT}-link-set").HasAttribute("disabled"));

        pane.Find($"{COMMENT}-link-address").Input("example.com");
        pane.Find($"{COMMENT}-link-set").Click();

        Assert.Equal([new LinkText("our site", "https://example.com")], _textArea.Links);
        Assert.Empty(pane.FindAll($"{COMMENT}-link"));
        Assert.Equal("[our site](https://example.com)", pane.Find(COMMENT).GetAttribute("value"));
        Assert.Empty(_textArea.Formats);
    }

    [Theory]
    [InlineData(" example.com/a ", "https://example.com/a")]
    [InlineData("http://example.com", "http://example.com")]
    [InlineData("HTTPS://example.com", "HTTPS://example.com")]
    [InlineData("omar@example.com", "mailto:omar@example.com")]
    [InlineData("Omar@Example.com", "mailto:Omar@Example.com")]
    [InlineData("youtube.com/@channel", "https://youtube.com/@channel")]
    [InlineData("medium.com/@sara", "https://medium.com/@sara")]
    [InlineData("mailto:omar@example.com", "mailto:omar@example.com")]
    [InlineData("mailto:omar@example.com,huda@example.com?subject=The%20hero", "mailto:omar@example.com,huda@example.com?subject=The%20hero")]
    public void Enter_in_the_link_box_sets_an_address_that_opens_for_readers_and_sends_no_comment(string typed, string address)
    {
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find(ButtonOf(COMMENT, "link")).Click();

        pane.Find($"{COMMENT}-link-address").Input(typed);
        pane.Find($"{COMMENT}-link-address").KeyDown(Key.Enter);

        Assert.Equal(address, Assert.Single(_textArea.Links).Address);
        Assert.Empty(Server.CallsTo<ICommentService>(service => service.AddCommentAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", "javascript:alert(1)", "Enter a web address.")]
    [InlineData("en", "not an address", "Enter a web address.")]
    [InlineData("en", "https://not an address", "Enter a web address.")]
    [InlineData("en", "nowhere", "Enter a web address.")]
    [InlineData("en", "Huda <huda@example.com>", "Enter a web address.")]
    [InlineData("en", "mailto:nobody", "Enter a web address.")]
    [InlineData("ar", "not an address", "أدخل عنوانًا على الويب.")]
    public void The_link_box_stays_open_and_says_so_when_the_address_is_none(string code, string typed, string refused)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find(ButtonOf(COMMENT, "link")).Click();
        Assert.Empty(pane.FindAll($"{COMMENT}-link [role=alert]"));

        pane.Find($"{COMMENT}-link-address").Input(typed);
        pane.Find($"{COMMENT}-link-set").Click();

        Assert.Equal(refused, pane.Find($"{COMMENT}-link [role=alert]").TextContent);
        Assert.Equal(pane.Find($"{COMMENT}-link [role=alert]").Id, pane.Find($"{COMMENT}-link-address").GetAttribute("aria-describedby"));
        Assert.Equal(typed, pane.Find($"{COMMENT}-link-address").GetAttribute("value"));
        Assert.Empty(_textArea.Links);

        pane.Find($"{COMMENT}-link-address").Input("example.com");
        Assert.Empty(pane.FindAll($"{COMMENT}-link [role=alert]"));
        pane.Find($"{COMMENT}-link-set").Click();

        Assert.Equal("https://example.com", Assert.Single(_textArea.Links).Address);
        Assert.Empty(pane.FindAll($"{COMMENT}-link"));
    }

    [Fact]
    public void Enter_that_ends_a_composed_word_and_an_empty_address_set_no_link_and_Escape_closes_the_box()
    {
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find(ButtonOf(COMMENT, "link")).Click();

        pane.Find($"{COMMENT}-link-address").KeyDown(Key.Enter);
        pane.Find($"{COMMENT}-link-address").Input("example.com");
        pane.Find($"{COMMENT}-link-address").KeyDown(new KeyboardEventArgs { Key = "Enter", IsComposing = true });
        Assert.NotNull(pane.Find($"{COMMENT}-link"));
        pane.Find($"{COMMENT}-link-address").KeyDown(Key.Escape);

        Assert.Empty(pane.FindAll($"{COMMENT}-link"));
        Assert.Empty(_textArea.Links);
    }

    [Fact]
    public void The_editor_shows_a_text_the_page_changed_but_not_again_what_the_person_wrote_in_it()
    {
        IRenderedComponent<TaskPane> pane = Show();
        int before = _textArea.ShownCount;

        pane.Find(COMMENT).Input("Written");
        Assert.Equal(before, _textArea.ShownCount);
        pane.Find("#comment-form").Submit();

        pane.WaitForAssertion(() => Assert.Equal(before + 1, _textArea.ShownCount));
        Assert.Equal(string.Empty, pane.Find(COMMENT).GetAttribute("value") ?? string.Empty);
    }

    [Fact]
    public void The_extensions_of_pictures_are_those_of_files_shown_as_pictures()
    {
        Assert.All(AttachmentMedia.PictureExtensions, extension => Assert.True(AttachmentMedia.Of($"file{extension}").IsPicture));
        Assert.Contains(".jpg", AttachmentMedia.PictureExtensions);
    }

    private static string ButtonOf(string field, string format) => $"{field}-toolbar [data-format={format}]";

    private IRenderedComponent<TaskPane> Show() => WaitUntilEditable(Render<TaskPane>(parameters => parameters
        .Add(pane => pane.TaskId, DefaultServerAnswers.SETUP_TASK)
        .AddCascadingValue(DefaultServerAnswers.ADMIN)));
}
