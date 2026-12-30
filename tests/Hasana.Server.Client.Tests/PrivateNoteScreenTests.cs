using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Attachments;
using Hasana.Application.HomePages;
using Hasana.Application.LiveUpdates;
using Hasana.Application.PrivateNotes;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.SignIn;
using Hasana.Domain.HomePages;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Forms;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>The Private notes Widget of the Home page, and the pane of the task made of a note.</summary>
public sealed class PrivateNoteScreenTests : LocalisedContextBase
{
    private const long PAPER = 7;
    private const long IDEAS = 5;
    private const long ADDED = 9;
    private const string TITLE = "#private-note-title";
    private const string TEXT = "#private-note-text";
    private const string PANE = "#new-task-pane";
    private const string LEAVE_DIALOG = "private-note-leave-dialog";

    private static readonly SignedInPerson ME = new(1, "Huda", IsWorkspaceAdmin: false, HasLetterShortcuts: true);
    private static readonly TimeSpan PAUSE = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SETTLE = TimeSpan.FromSeconds(5);

    private readonly StubBrowserDocument _page = new();
    private readonly StubBrowserElements _elements = new();
    private readonly StubBrowserTextArea _textArea = new();
    private readonly StubBrowserFiles _files = new();
    private readonly StubChangeFeed _feed = new();
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);
    private readonly List<PrivateNoteDetail> _notes = [NoteOf(PAPER, ("Paper", "<p>Buy <strong>A4</strong></p>")), NoteOf(IDEAS, ("Ideas", string.Empty))];

    private IReadOnlyList<PrivateNoteTitleForm> Titles => Server.Sent<IPrivateNoteService, PrivateNoteTitleForm>(service => service.RenameNoteAsync(default!, default));

    private IReadOnlyList<PrivateNoteTextForm> Texts => Server.Sent<IPrivateNoteService, PrivateNoteTextForm>(service => service.DescribeNoteAsync(default!, default));

    private IReadOnlyList<PrivateNoteTaskForm> Turned => Server.Sent<IPrivateNoteService, PrivateNoteTaskForm>(service => service.TurnIntoTaskAsync(default!, default));

    public PrivateNoteScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(_textArea);
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDocument>(_page);
        Services.AddSingleton<IBrowserFiles>(_files);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(_clock);
        Server.Answer<IHomePageService, WidgetArrangement>(service => service.GetArrangementAsync(default), new WidgetArrangement([new WidgetPlace(WidgetKind.PrivateNotes)], true));
        DefaultServerAnswers.AnswerRights(Server, _ => new TeamRights(null, TeamRight.Lead | TeamRight.WorkOnProjects));
        Server.Answer<IPrivateNoteService, IReadOnlyList<PrivateNoteSummary>>(service => service.GetNotesAsync(default), () => _notes.Select(note => new PrivateNoteSummary(note.Id, note.Title, note.Title.Length == 0 ? note.Text.Description : string.Empty)).ToList());
        Server.Answer<IPrivateNoteService, long, PrivateNoteDetail>(service => service.GetNoteAsync(0, default), id => _notes.Single(note => note.Id == id));
        Server.Answer<IPrivateNoteService, long>(service => service.AddNoteAsync(default), () =>
        {
            _notes.Insert(0, NoteOf(ADDED, (string.Empty, string.Empty)));
            return ADDED;
        });
        Server.Answer<IPrivateNoteService, long>(service => service.DeleteNoteAsync(0, default), id => _notes.RemoveAll(note => note.Id == id));
        Server.Answer<IAttachmentService, long>(service => service.RemoveAsync(0, default), id => _notes[0] = _notes[0] with { Files = _notes[0].Files.Where(file => file.Id != id).ToList() });
        Server.Answer<IPrivateNoteService, PrivateNoteTaskForm, long>(service => service.TurnIntoTaskAsync(default!, default), form =>
        {
            _notes.RemoveAll(note => note.Id == form.NoteId);
            return DefaultServerAnswers.SETUP_TASK;
        });
        AcceptSaves();
    }

    [Theory]
    [InlineData("en", "No notes yet. What you write here is for you alone, until you turn it into a task.", "Add note", "Untitled note")]
    [InlineData("ar", "لا ملاحظات بعد. ما تكتبه هنا لك وحدك، إلى أن تحوّله إلى مهمة.", "إضافة ملاحظة", "ملاحظة بلا عنوان")]
    public void An_empty_Widget_says_what_shows_there_and_Add_opens_a_new_note_on_its_title(string code, string none, string add, string untitled)
    {
        UseLanguage(code);
        _notes.Clear();
        IRenderedComponent<Home> home = Show();
        Assert.Contains(none, home.Find("#private-notes").TextContent, StringComparison.Ordinal);
        Assert.Equal(add, home.Find("#add-private-note").TextContent.Trim());
        AssertFitsAPhone(home);

        home.Find("#add-private-note").Click();

        home.WaitForElement(TITLE);
        Assert.Equal([untitled], TitlesOf(home));
        Assert.Equal([TITLE[1..]], _elements.Focused.Where(id => id == TITLE[1..]));
        Assert.Equal([TITLE[1..]], _elements.CaretsPutBack);
        AssertFitsAPhone(home);
    }

    [Theory]
    [InlineData("en", "Turn into a task", "Delete note")]
    [InlineData("ar", "تحويل إلى مهمة", "حذف الملاحظة")]
    public void Titles_are_a_row_of_buttons_and_the_pressed_one_stands_open_under_them(string code, string turn, string delete)
    {
        UseLanguage(code);
        IRenderedComponent<Home> home = Show();

        Assert.Equal(["Paper", "Ideas"], TitlesOf(home));
        Assert.Equal("Paper", home.Find(TITLE).GetAttribute("value"));
        Assert.Equal("A4", home.Find($"{TEXT}-text strong").TextContent);
        Assert.Equal(turn, home.Find("#turn-private-note").TextContent.Trim());
        Assert.Equal(delete, home.Find("#delete-private-note").TextContent.Trim());
        AssertFitsAPhone(home);

        TitleOf(home, IDEAS).Click();

        home.WaitForAssertion(() => Assert.Equal("Ideas", home.Find(TITLE).GetAttribute("value")));
        Assert.Equal("true", TitleOf(home, IDEAS).GetAttribute("aria-pressed"));
        Assert.Equal("false", TitleOf(home, PAPER).GetAttribute("aria-pressed"));
    }

    [Fact]
    public void The_title_and_the_text_save_themselves_two_seconds_after_typing_and_the_button_follows_the_title()
    {
        IRenderedComponent<Home> home = Show();

        home.Find(TITLE).Input("Paper and ink");
        Assert.Equal(["Paper and ink", "Ideas"], TitlesOf(home));
        home.Find("#edit-private-note-text").Click();
        home.Find(TEXT).Input("Buy **A3**");
        Assert.Empty(Titles);
        _clock.Advance(PAUSE);

        home.WaitForAssertion(() => Assert.Equal((PAPER, "Paper and ink"), (Assert.Single(Titles).NoteId, Titles[0].Title)));
        home.WaitForAssertion(() => Assert.Equal((PAPER, "Buy **A3**"), (Assert.Single(Texts).NoteId, Texts[0].Description)));
        Assert.Empty(home.FindAll("[role=alert]"));
    }

    [Fact]
    public async Task Closing_the_page_sends_what_is_left_of_both()
    {
        IRenderedComponent<Home> home = Show();
        home.Find(TITLE).Input("Paper and ink");
        home.Find("#edit-private-note-text").Click();
        home.Find(TEXT).Input("Buy A3");

        await home.InvokeAsync(_page.LeaveAsync);

        Assert.Equal("Paper and ink", Assert.Single(Titles).Title);
        Assert.Equal("Buy A3", Assert.Single(Texts).Description);
    }

    [Fact]
    public void Opening_another_note_saves_the_open_one_first()
    {
        IRenderedComponent<Home> home = Show();
        home.Find(TITLE).Input("Paper and ink");

        TitleOf(home, IDEAS).Click();

        home.WaitForAssertion(() => Assert.Equal("Ideas", home.Find(TITLE).GetAttribute("value")));
        Assert.Equal("Paper and ink", Assert.Single(Titles).Title);
        Assert.Empty(_elements.OpenedDialogs);
    }

    [Fact]
    public void Words_that_cannot_be_saved_are_said_so_and_asked_about_once_before_they_are_lost()
    {
        Server.Fault<IPrivateNoteService>(service => service.RenameNoteAsync(default!, default), new HttpRequestException("Offline"));
        Server.Fault<IPrivateNoteService>(service => service.DescribeNoteAsync(default!, default), new HttpRequestException("Offline"));
        IRenderedComponent<Home> home = Show();
        home.Find(TITLE).Input("Paper and ink");
        home.Find("#edit-private-note-text").Click();
        home.Find(TEXT).Input("Buy A3");
        _clock.Advance(PAUSE);
        home.WaitForAssertion(() => Assert.Equal(2, home.FindAll("#private-note [role=alert]").Count));

        Services.GetRequiredService<NavigationManager>().NavigateTo("/teams");
        _clock.Advance(SETTLE);

        home.WaitForAssertion(() => Assert.Equal([LEAVE_DIALOG], _elements.OpenedDialogs));
        home.Find("#private-note-leave").Click();
        home.WaitForAssertion(() => Assert.EndsWith("/teams", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal));
        Assert.Equal([LEAVE_DIALOG], _elements.OpenedDialogs);
    }

    [Fact]
    public void Taking_the_Widget_off_asks_first_when_words_would_be_lost()
    {
        Server.Refuse<IPrivateNoteService>(service => service.RenameNoteAsync(default!, default), Refusal.UnknownPrivateNote);
        IRenderedComponent<Home> home = Show();
        home.Find(TITLE).Input("Paper and ink");
        home.Find("#widget-privatenotes-actions-button").Click();

        home.Find("#widget-privatenotes-remove").Click();

        home.WaitForAssertion(() => Assert.Equal([LEAVE_DIALOG], _elements.OpenedDialogs));
        Assert.Empty(Server.CallsTo<IHomePageService>(service => service.RemoveWidgetAsync(default!, default)));
    }

    [Fact]
    public void Files_go_on_the_note_and_links_are_not_offered()
    {
        IRenderedComponent<Home> home = Show();
        Assert.Contains("brief-7.pdf", home.Find("#private-note-files").TextContent, StringComparison.Ordinal);
        Assert.Empty(home.FindAll("#private-note-attach-link"));
        home.Find("#edit-private-note-text").Click();
        Assert.Null(home.FindComponent<RichTextField>().Instance.MentionTaskId);

        home.Find("#private-note-attach-file").Change("picked");

        home.WaitForAssertion(() => Assert.Contains($"{PAPER}", Assert.Single(_files.Sent).Address, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("en", "Delete this note and its files for good?", "Keep it")]
    [InlineData("ar", "هل تريد حذف هذه الملاحظة وملفاتها نهائيًا؟", "إبقاؤها")]
    public void Deleting_asks_in_the_same_place_and_opens_the_next_note(string code, string question, string keep)
    {
        UseLanguage(code);
        IRenderedComponent<Home> home = Show();

        home.Find("#delete-private-note").Click();
        Assert.Contains(question, home.Find("#private-note").TextContent, StringComparison.Ordinal);
        Assert.Equal(keep, home.Find("#delete-private-note-keep").TextContent.Trim());
        Assert.Equal("delete-private-note-keep", _elements.Focused[^1]);
        AssertFitsAPhone(home);
        home.Find("#delete-private-note-keep").Click();
        Assert.Empty(Server.CallsTo<IPrivateNoteService>(service => service.DeleteNoteAsync(0, default)));

        home.Find("#delete-private-note").Click();
        home.Find("#delete-private-note-confirm").Click();

        home.WaitForAssertion(() => Assert.Equal(["Ideas"], TitlesOf(home)));
        Assert.Equal([PAPER], Server.Sent<IPrivateNoteService, long>(service => service.DeleteNoteAsync(0, default)));
        home.WaitForAssertion(() => Assert.Equal("Ideas", home.Find(TITLE).GetAttribute("value")));
        Assert.Equal($"private-note-{IDEAS}-open", _elements.Focused[^1]);
        Assert.Empty(_elements.OpenedDialogs);
    }

    [Fact]
    public async Task The_address_of_a_note_opens_it_and_brings_the_notes_into_view()
    {
        Show();
        Assert.Empty(_elements.ScrolledInto);
        await DisposeComponentsAsync();

        Services.GetRequiredService<NavigationManager>().NavigateTo(Home.PathOfNote(IDEAS));
        IRenderedComponent<Home> home = Show();

        home.WaitForAssertion(() => Assert.Equal(["widget-privatenotes"], _elements.ScrolledInto));
        Assert.Equal("Ideas", home.Find(TITLE).GetAttribute("value"));
    }

    [Fact]
    public async Task A_note_asked_for_on_the_open_page_opens_once_it_is_listed()
    {
        IRenderedComponent<Home> home = Show();
        _notes.Insert(0, NoteOf(ADDED, ("Draw the map", string.Empty)));

        await home.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo(Home.PathOfNote(ADDED)));

        home.WaitForAssertion(() => Assert.Equal("Draw the map", home.Find(TITLE).GetAttribute("value")));
        home.WaitForAssertion(() => Assert.Equal(["widget-privatenotes"], _elements.ScrolledInto));
        await home.Find($"#private-note-{PAPER}-open").ClickAsync();
        await home.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.PrivateNotes, ME.Id)));
        Assert.Equal("Paper", home.Find(TITLE).GetAttribute("value"));
    }

    [Fact]
    public void Turning_a_note_into_a_task_without_a_project_to_add_to_does_not_send_the_person_to_their_notes()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerRights(Server, _ => TeamRights.NONE);
        IRenderedComponent<Home> home = Show();

        home.Find("#turn-private-note").Click();

        Assert.Contains("keep this as a private note", home.WaitForElement("#no-project-help").TextContent, StringComparison.Ordinal);
        Assert.Empty(home.FindAll("#no-project-help a, #no-project-note"));
    }

    [Theory]
    [InlineData("en", "From your note")]
    [InlineData("ar", "من ملاحظتك")]
    public void Turning_a_note_into_a_task_opens_a_pane_with_all_of_it_and_closing_that_leaves_the_note(string code, string taken)
    {
        UseLanguage(code);
        IRenderedComponent<Home> home = Show();

        home.Find("#turn-private-note").Click();

        home.WaitForElement("#private-note-taken-text");
        Assert.Equal("Paper", home.Find("#new-task-name").GetAttribute("value"));
        Assert.Equal(taken, home.Find("#private-note-taken").GetAttribute("aria-label"));
        Assert.Equal("Buy A4", home.Find("#private-note-taken-text").TextContent.Trim());
        Assert.Contains("brief-7.pdf", home.Find("#private-note-taken-files").TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(home);

        home.Find("#close-new-task").Click();

        Assert.Empty(home.FindAll(PANE));
        Assert.Empty(Turned);
        Assert.Equal(["Paper", "Ideas"], TitlesOf(home));
        Assert.Equal("turn-private-note", _elements.Focused[^1]);
    }

    [Fact]
    public void The_note_goes_once_its_task_is_created_with_the_last_words_saved_before()
    {
        IRenderedComponent<Home> home = Show();
        home.Find("#turn-private-note").Click();
        home.Find(TITLE).Input("Paper and ink");
        home.Find("#new-task-name").Change("Order the paper");
        PickProject(home);

        home.Find("#new-task-form").Submit();

        home.WaitForAssertion(() => Assert.EndsWith($"?task={DefaultServerAnswers.SETUP_TASK}", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal));
        PrivateNoteTaskForm sent = Assert.Single(Turned);
        Assert.Equal((PAPER, "Order the paper", DefaultServerAnswers.LAUNCH), (sent.NoteId, sent.Name, sent.ProjectId));
        Assert.Equal("Paper and ink", Assert.Single(Titles).Title);
        home.WaitForAssertion(() => Assert.Equal(["Ideas"], TitlesOf(home)));
    }

    [Fact]
    public void No_task_is_made_of_a_note_that_is_not_all_saved_and_a_refused_one_leaves_the_note()
    {
        Server.Refuse<IPrivateNoteService>(service => service.RenameNoteAsync(default!, default), Refusal.PrivateNoteTitleTooLong);
        IRenderedComponent<Home> home = Show();
        home.Find(TITLE).Input("Paper and ink");
        home.Find("#turn-private-note").Click();
        PickProject(home);

        home.Find("#new-task-form").Submit();

        home.WaitForAssertion(() => Assert.Contains("Part of the note is not saved yet.", home.Find(PANE).TextContent, StringComparison.Ordinal));
        Assert.Empty(Turned);

        AcceptSaves();
        Server.Refuse<IPrivateNoteService>(service => service.TurnIntoTaskAsync(default!, default), Refusal.UnknownProject);
        home.Find("#new-task-form").Submit();

        home.WaitForAssertion(() => Assert.Single(Turned));
        Assert.NotEmpty(home.FindAll(PANE));
        Assert.Equal(["Paper and ink", "Ideas"], TitlesOf(home));
    }

    [Fact]
    public void A_file_on_its_way_to_a_note_left_for_another_holds_its_task_back()
    {
        TaskCompletionSource sent = new();
        _files.Gate = sent.Task;
        IRenderedComponent<Home> home = Show();
        home.Find("#private-note-attach-file").Change("picked");
        home.Find("#turn-private-note").Click();
        PickProject(home);
        TitleOf(home, IDEAS).Click();
        home.WaitForAssertion(() => Assert.Equal("Ideas", home.Find(TITLE).GetAttribute("value")));

        home.Find("#new-task-form").Submit();

        home.WaitForAssertion(() => Assert.Contains("Part of the note is not saved yet.", home.Find(PANE).TextContent, StringComparison.Ordinal));
        Assert.Empty(Turned);

        sent.SetResult();
        home.WaitForAssertion(() =>
        {
            home.Find("#new-task-form").Submit();
            Assert.Equal(PAPER, Assert.Single(Turned).NoteId);
        });
    }

    [Fact]
    public void What_is_added_to_a_note_left_and_opened_again_holds_its_task_back_too()
    {
        TaskCompletionSource sent = new();
        _files.Gate = sent.Task;
        IRenderedComponent<Home> home = Show();
        home.Find("#turn-private-note").Click();
        PickProject(home);
        TitleOf(home, IDEAS).Click();
        home.WaitForAssertion(() => Assert.Equal("Ideas", home.Find(TITLE).GetAttribute("value")));
        TitleOf(home, PAPER).Click();
        home.WaitForAssertion(() => Assert.Equal("Paper", home.Find(TITLE).GetAttribute("value")));
        home.Find("#private-note-attach-file").Change("picked");

        home.Find("#new-task-form").Submit();

        home.WaitForAssertion(() => Assert.Contains("Part of the note is not saved yet.", home.Find(PANE).TextContent, StringComparison.Ordinal));
        Assert.Empty(Turned);

        home.Find(TITLE).Input("Paper and ink");
        sent.SetResult();
        home.WaitForAssertion(() =>
        {
            home.Find("#new-task-form").Submit();
            Assert.Equal(PAPER, Assert.Single(Turned).NoteId);
        });
        Assert.Equal("Paper and ink", Assert.Single(Titles).Title);
    }

    [Theory]
    [InlineData("en", "for good?", "Delete file", "Keep it")]
    [InlineData("ar", "نهائيًا؟", "حذف الملف", "إبقاؤه")]
    public void Deleting_a_file_asks_in_its_place(string code, string question, string delete, string keep)
    {
        UseLanguage(code);
        IRenderedComponent<Home> home = Show();

        home.Find("#remove-private-note-files-70").Click();

        IElement file = home.Find("#private-note-files-70");
        Assert.Contains("brief-7.pdf", file.TextContent, StringComparison.Ordinal);
        Assert.Contains(question, file.TextContent, StringComparison.Ordinal);
        Assert.Equal([delete, keep], file.QuerySelectorAll("button").Select(button => button.TextContent.Trim()));
        Assert.Equal("remove-private-note-files-70-keep", _elements.Focused[^1]);
        AssertFitsAPhone(home);
        home.Find("#remove-private-note-files-70-keep").Click();
        Assert.Equal("remove-private-note-files-70", _elements.Focused[^1]);
        Assert.Empty(Server.CallsTo<IAttachmentService>(service => service.RemoveAsync(0, default)));

        home.Find("#remove-private-note-files-70").Click();
        home.Find("#remove-private-note-files-70-confirm").Click();

        home.WaitForAssertion(() => Assert.Empty(home.FindAll("#private-note-files")));
        Assert.Equal([70], Server.Sent<IAttachmentService, long>(service => service.RemoveAsync(0, default)));
        Assert.Equal("private-note-attach-file", _elements.Focused[^1]);
    }

    [Theory]
    [InlineData("en", "Untitled note", "Untitled note 2")]
    [InlineData("ar", "ملاحظة بلا عنوان", "ملاحظة بلا عنوان 2")]
    public void Notes_without_a_title_go_by_their_first_words_or_a_number(string code, string untitled, string second)
    {
        UseLanguage(code);
        _notes.Clear();
        _notes.AddRange([NoteOf(4, (string.Empty, string.Empty)), NoteOf(3, (string.Empty, "<p>Buy A4</p>")) with { Text = new SavedDescription("Buy A4", "<p>Buy A4</p>", 1) }, NoteOf(2, (string.Empty, string.Empty))]);

        Assert.Equal([second, "Buy A4", untitled], TitlesOf(Show()));
    }

    [Fact]
    public async Task A_new_note_takes_its_title_before_the_server_answers_which_is_kept_after()
    {
        TaskCompletionSource<long> adding = Server.Hold<IPrivateNoteService, long>(service => service.AddNoteAsync(default));
        IRenderedComponent<Home> home = Show();

        home.Find("#add-private-note").Click();
        Task typing = home.WaitForElement("#private-note-adding input").InputAsync("Ink");
        _notes.Insert(0, NoteOf(ADDED, (string.Empty, string.Empty)));
        adding.SetResult(ADDED);
        await typing;

        home.WaitForAssertion(() => Assert.Equal("Ink", home.Find(TITLE).GetAttribute("value")));
        Assert.Empty(home.FindAll("#private-note-adding"));
        Assert.Single(Server.CallsTo<IPrivateNoteService>(service => service.AddNoteAsync(default)));
    }

    [Fact]
    public void A_deleted_note_goes_before_the_server_answers_and_returns_when_that_is_refused()
    {
        TaskCompletionSource<object?> deleting = Server.Hold<IPrivateNoteService>(service => service.DeleteNoteAsync(0, default));
        IRenderedComponent<Home> home = Show();

        home.Find("#delete-private-note").Click();
        home.Find("#delete-private-note-confirm").Click();

        home.WaitForAssertion(() => Assert.Equal(["Ideas"], TitlesOf(home)));
        deleting.SetException(new RefusedException(Refusal.UnknownPrivateNote));
        home.WaitForAssertion(() => Assert.Equal(["Paper", "Ideas"], TitlesOf(home)));
        Assert.NotEmpty(home.FindAll("[role=alert]"));
    }

    [Theory]
    [InlineData("en", "You can keep 100 private notes at most. Delete one, or turn one into a task.")]
    [InlineData("ar", "يمكنك الاحتفاظ بـ100 ملاحظة خاصة على الأكثر. احذف واحدة أو حوّلها إلى مهمة.")]
    public void One_note_too_many_is_refused_in_words(string code, string words)
    {
        UseLanguage(code);
        Server.Refuse<IPrivateNoteService>(service => service.AddNoteAsync(default), Refusal.TooManyPrivateNotes);
        IRenderedComponent<Home> home = Show();

        home.Find("#add-private-note").Click();

        home.WaitForAssertion(() => Assert.Contains(words, home.Find("#private-notes").TextContent, StringComparison.Ordinal));
        Assert.Equal(2, TitlesOf(home).Count);
    }

    [Fact]
    public async Task What_the_person_writes_on_another_device_shows_here()
    {
        IRenderedComponent<Home> home = Show();
        _notes[0] = NoteOf(PAPER, ("Paper and ink", string.Empty)) with { TitleVersion = 2, Text = new SavedDescription("Buy A3", "<p>Buy A3</p>", 2) };

        await home.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.PrivateNotes, ME.Id)));

        home.WaitForAssertion(() => Assert.Equal("Paper and ink", home.Find(TITLE).GetAttribute("value")));
        Assert.Equal("Buy A3", home.Find($"{TEXT}-text").TextContent.Trim());
        Assert.Equal(["Paper and ink", "Ideas"], TitlesOf(home));
    }

    [Fact]
    public async Task The_button_shows_a_title_written_on_another_device_after_one_typed_here()
    {
        IRenderedComponent<Home> home = Show();
        home.Find(TITLE).Input("Paper");
        home.Find(TITLE).Input("Paper and ink");
        _clock.Advance(PAUSE);
        home.WaitForAssertion(() => Assert.Single(Titles));
        _notes[0] = _notes[0] with { Title = "Ink", TitleVersion = 5 };

        await home.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.PrivateNotes, ME.Id)));

        home.WaitForAssertion(() => Assert.Equal("Ink", home.Find(TITLE).GetAttribute("value")));
        Assert.Equal(["Ink", "Ideas"], TitlesOf(home));
    }

    private static PrivateNoteDetail NoteOf(long id, (string Title, string Html) words) =>
        new(id, words.Title, 1, new SavedDescription(words.Html.Length == 0 ? string.Empty : "Buy **A4**", words.Html, 1),
            id == PAPER ? [new AttachmentView(70, "brief-7.pdf", null, 2048, false, DefaultServerAnswers.HUDA, DefaultServerAnswers.POSTED, true)] : []);

    private static IReadOnlyList<string> TitlesOf(IRenderedComponent<Home> home) => home.FindAll("#private-note-titles button").Select(button => button.TextContent.Trim()).ToList();

    private static IElement TitleOf(IRenderedComponent<Home> home, long id) => home.Find($"#private-note-{id}-open");

    private static void PickProject(IRenderedComponent<Home> home)
    {
        home.Find("#new-task-project").Click();
        home.FindAll("#new-task-project-menu [role=option] button").Single(option => option.TextContent.Contains("Launch", StringComparison.Ordinal)).Click();
    }

    private IRenderedComponent<Home> Show()
    {
        IRenderedComponent<Home> home = RenderSignedIn<Home>(ME);
        home.WaitForElement("#private-notes");
        return home;
    }

    private void AcceptSaves()
    {
        Server.Answer<IPrivateNoteService, PrivateNoteTitleForm, SavedDescription>(service => service.RenameNoteAsync(default!, default), form =>
        {
            int index = _notes.FindIndex(note => note.Id == form.NoteId);
            _notes[index] = _notes[index] with { Title = form.Title, TitleVersion = _notes[index].TitleVersion + 1 };
            return new SavedDescription(form.Title, string.Empty, _notes[index].TitleVersion);
        });
        Server.Answer<IPrivateNoteService, PrivateNoteTextForm, SavedDescription>(service => service.DescribeNoteAsync(default!, default), form =>
            new SavedDescription(form.Description, $"<p>{form.Description}</p>", 2));
    }
}
