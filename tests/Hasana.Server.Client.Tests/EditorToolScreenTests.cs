using Bunit;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>The bar over a phone's keyboard and the buttons on a table of a text.</summary>
public sealed class EditorToolScreenTests : LocalisedContextBase
{
    private const string COMMENT = "#comment-body";
    private const string DESCRIPTION = "#task-description";
    private const string PHONE_BAR = $"{COMMENT}-phone-bar";
    private const string TABLE_TOOLS = $"{COMMENT}-table-tools";

    private readonly StubBrowserTextArea _textArea = new() { Answer = "Changed" };
    private readonly StubBrowserDocument _document = new();
    private readonly StubBrowserFiles _files = new();

    public EditorToolScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(_textArea);
        Services.AddSingleton<IBrowserDocument>(_document);
        Services.AddSingleton<IBrowserFiles>(_files);
    }

    [Theory]
    [InlineData("en", "Writing tools", "Mention", "Picture or file", "Formatting", "Undo")]
    [InlineData("ar", "أدوات الكتابة", "إشارة", "صورة أو ملف", "التنسيق", "تراجع")]
    public async Task A_phone_has_mention_picture_formatting_and_undo_over_its_keyboard_in_place_of_the_bar(string code, string tools, params string[] names)
    {
        UseLanguage(code);
        await _document.ResizeAsync(true);
        IRenderedComponent<TaskPane> pane = Show();
        await pane.EditDescriptionAsync();

        Assert.Empty(pane.FindAll(".editor-bar"));
        foreach (string field in new[] { COMMENT, DESCRIPTION })
        {
            Assert.Equal(tools, pane.Find($"{field}-phone-bar-main").GetAttribute("aria-label"));
            Assert.Equal(names, pane.FindAll($"{field}-phone-bar-main button").Select(button => button.GetAttribute("aria-label")));
        }

        AssertFitsAPhone(pane);
    }

    [Fact]
    public async Task Aa_opens_and_closes_a_row_with_all_the_formats()
    {
        await _document.ResizeAsync(true);
        IRenderedComponent<TaskPane> pane = Show();
        Assert.True(pane.Find($"{COMMENT}-toolbar").HasAttribute("hidden"));
        Assert.Equal("false", pane.Find($"{PHONE_BAR}-formats").GetAttribute("aria-expanded"));

        pane.Find($"{PHONE_BAR}-formats").Click();

        Assert.False(pane.Find($"{COMMENT}-toolbar").HasAttribute("hidden"));
        Assert.Equal("true", pane.Find($"{PHONE_BAR}-formats").GetAttribute("aria-expanded"));
        Assert.Equal(COMMENT[1..] + "-toolbar", pane.Find($"{PHONE_BAR}-formats").GetAttribute("aria-controls"));
        Assert.Equal(Enum.GetValues<EditorFormat>().Length + 1, pane.FindAll($"{COMMENT}-toolbar button").Count);

        pane.Find($"{COMMENT}-toolbar [data-format=table]").Click();

        Assert.Equal([EditorFormat.Table], _textArea.Formats);
        Assert.False(pane.Find($"{COMMENT}-toolbar").HasAttribute("hidden"));

        pane.Find($"{PHONE_BAR}-formats").Click();

        Assert.True(pane.Find($"{COMMENT}-toolbar").HasAttribute("hidden"));
    }

    [Fact]
    public async Task The_phone_bar_types_the_sign_of_a_mention_lets_the_person_choose_files_and_takes_back_the_last_change()
    {
        await _document.ResizeAsync(true);
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find($"{PHONE_BAR}-mention").Click();
        pane.Find($"{PHONE_BAR}-file").Click();
        pane.Find($"{PHONE_BAR}-undo").Click();

        Assert.Equal(['@'], _textArea.Signs);
        Assert.Single(_files.Opened);
        Assert.Equal(1, _textArea.UndoCount);
        Assert.Equal("Changed", pane.Find(COMMENT).GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", "Picture or file")]
    [InlineData("ar", "صورة أو ملف")]
    public async Task A_phone_whose_editor_cannot_start_keeps_a_button_that_chooses_files(string code, string name)
    {
        UseLanguage(code);
        _textArea.IsScriptMissing = true;
        await _document.ResizeAsync(true);
        IRenderedComponent<TaskPane> pane = Show();
        await pane.EditDescriptionAsync();

        await pane.WaitForElement($"{DESCRIPTION}-file-pick").ClickAsync();

        Assert.Single(pane.FindAll(".editor-bar"));
        Assert.Equal(name, Assert.Single(pane.FindAll(".editor-bar button")).GetAttribute("aria-label"));
        Assert.Single(_files.Opened);
        AssertFitsAPhone(pane);
    }

    [Fact]
    public async Task A_phone_whose_editor_is_slow_to_start_shows_a_button_that_chooses_files_until_it_has()
    {
        FakeTimeProvider clock = new(DefaultServerAnswers.POSTED);
        Services.AddSingleton<TimeProvider>(clock);
        TaskCompletionSource loading = new();
        _textArea.Loading = loading.Task;
        await _document.ResizeAsync(true);
        IRenderedComponent<TaskPane> pane = Show();
        await pane.EditDescriptionAsync();
        Assert.Empty(pane.FindAll($"{DESCRIPTION}-file-pick"));

        clock.Advance(IBrowserFiles.LOAD_LIMIT);

        pane.WaitForElement($"{DESCRIPTION}-file-pick");

        loading.SetResult();

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll($"{DESCRIPTION}-file-pick")));
    }

    [Fact]
    public async Task A_window_that_grows_wider_than_a_phone_gets_the_bar_of_a_computer()
    {
        await _document.ResizeAsync(true);
        IRenderedComponent<TaskPane> pane = Show();
        Assert.Empty(pane.FindAll(TABLE_TOOLS));

        await _document.ResizeAsync(false);

        Assert.Empty(pane.FindAll(PHONE_BAR));
        Assert.NotNull(pane.Find($"{COMMENT}-field > .editor-bar"));
        Assert.NotNull(pane.Find(TABLE_TOOLS));
    }

    [Theory]
    [InlineData("en", "Table", "Add column", "Add row", "Delete row", "Delete column", "Delete table")]
    [InlineData("ar", "جدول", "إضافة عمود", "إضافة صف", "حذف الصف", "حذف العمود", "حذف الجدول")]
    public async Task A_table_the_cursor_is_in_has_named_buttons_on_it_on_a_computer(string code, string table, string addColumn, string addRow, params string[] deletions)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show();
        Assert.True(pane.Find(TABLE_TOOLS).HasAttribute("hidden"));

        await _textArea.Started[0].TableChanged(new TableAtCursor(true, true));

        Assert.False(pane.Find(TABLE_TOOLS).HasAttribute("hidden"));
        Assert.Equal(table, pane.Find(TABLE_TOOLS).GetAttribute("aria-label"));
        Assert.Equal(addColumn, pane.Find($"{TABLE_TOOLS}-add-column").GetAttribute("aria-label"));
        Assert.Equal(addRow, pane.Find($"{TABLE_TOOLS}-add-row").GetAttribute("aria-label"));

        pane.Find($"{TABLE_TOOLS}-add-column").Click();
        pane.Find($"{TABLE_TOOLS}-add-row").Click();
        pane.Find($"{TABLE_TOOLS}-more-button").Click();
        Assert.Equal(deletions, pane.FindAll($"{TABLE_TOOLS}-more-menu button").Select(button => button.TextContent.Trim()));
        pane.Find($"{TABLE_TOOLS}-DeleteTable").Click();

        Assert.Equal([TableEdit.AddColumn, TableEdit.AddRow, TableEdit.DeleteTable], _textArea.TableEdits);
        Assert.Empty(pane.FindAll($"{TABLE_TOOLS}-more-menu button"));

        await _textArea.Started[0].TableChanged(null);

        Assert.True(pane.Find(TABLE_TOOLS).HasAttribute("hidden"));
    }

    [Theory]
    [InlineData("en", "Add row", "Add column", "Delete row", "Delete column", "Delete table")]
    [InlineData("ar", "إضافة صف", "إضافة عمود", "حذف الصف", "حذف العمود", "حذف الجدول")]
    public async Task A_phone_has_the_table_buttons_in_a_row_over_its_bar(string code, params string[] names)
    {
        UseLanguage(code);
        await _document.ResizeAsync(true);
        IRenderedComponent<TaskPane> pane = Show();
        Assert.True(pane.Find($"{PHONE_BAR}-table").HasAttribute("hidden"));

        await _textArea.Started[0].TableChanged(new TableAtCursor(CanDeleteRow: false, CanDeleteColumn: true));

        Assert.False(pane.Find($"{PHONE_BAR}-table").HasAttribute("hidden"));
        Assert.Equal(names, pane.FindAll($"{PHONE_BAR}-table button").Select(button => button.TextContent.Trim()));
        Assert.True(pane.Find($"{PHONE_BAR}-DeleteRow").HasAttribute("disabled"));

        pane.Find($"{PHONE_BAR}-DeleteColumn").Click();

        Assert.Equal([TableEdit.DeleteColumn], _textArea.TableEdits);
    }

    [Fact]
    public async Task The_headings_of_a_table_and_its_only_column_cannot_be_deleted()
    {
        IRenderedComponent<TaskPane> pane = Show();
        await _textArea.Started[0].TableChanged(new TableAtCursor(CanDeleteRow: false, CanDeleteColumn: false));

        pane.Find($"{TABLE_TOOLS}-more-button").Click();

        Assert.True(pane.Find($"{TABLE_TOOLS}-DeleteRow").HasAttribute("disabled"));
        Assert.True(pane.Find($"{TABLE_TOOLS}-DeleteColumn").HasAttribute("disabled"));
        Assert.False(pane.Find($"{TABLE_TOOLS}-DeleteTable").HasAttribute("disabled"));
    }

    private IRenderedComponent<TaskPane> Show() => WaitUntilEditable(Render<TaskPane>(parameters => parameters
        .Add(pane => pane.TaskId, DefaultServerAnswers.SETUP_TASK)
        .AddCascadingValue(DefaultServerAnswers.ADMIN)));
}
