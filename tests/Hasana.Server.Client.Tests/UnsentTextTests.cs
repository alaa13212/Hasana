using AngleSharp.Dom;
using Bunit;
using Hasana.Application.PrivateNotes;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.Tasks;
using Hasana.Domain.Comments;
using Hasana.RemoteService;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What becomes of a description or Private note typed without a connection.</summary>
public sealed class UnsentTextTests : LocalisedContextBase
{
    private const long ME = 1;
    private const string TEXT = "#task-description";
    private const string NOTE = "#task-description-unsaved";
    private const string COMPARISON = "#task-description-comparison";

    private static readonly TimeSpan PAUSE = TimeSpan.FromSeconds(2);
    private static readonly TaskDetail TASK = DefaultServerAnswers.SETUP_TASK_DETAIL;
    private static readonly UnsentPlace PLACE = new(UnsentKind.TaskDescription, TASK.Id);

    private readonly StubBrowserStorage _storage = new();
    private readonly StubBrowserDocument _page = new();
    private readonly StubBrowserElements _elements = new();
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);

    private IUnsentTexts Unsent => Services.GetRequiredService<IUnsentTexts>();

    private IReadOnlyList<TaskDescriptionForm> Saves => Server.Sent<ITaskService, TaskDescriptionForm>(service => service.DescribeTaskAsync(default!, default));

    public UnsentTextTests()
    {
        Services.AddSingleton<IBrowserStorage>(_storage);
        Services.AddSingleton<IBrowserDocument>(_page);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<TimeProvider>(_clock);
        Server.Answer<ITaskService>(service => service.LeaveTaskDescriptionAsync(0, default));
        RefuseSaves(Refusal.NoConnection);
    }

    [Theory]
    [InlineData("en", "No connection. Your text is stored on this device and sent once the connection is back.")]
    [InlineData("ar", "لا يوجد اتصال. نصك محفوظ على هذا الجهاز ويُرسل عند عودة الاتصال.")]
    public async Task A_description_typed_without_a_connection_is_stored_here_and_says_so(string code, string words)
    {
        UseLanguage(code);
        await Unsent.OpenAsync(ME);
        IRenderedComponent<TaskDescription> task = await TypeAsync("Ink");

        Assert.Equal(words, task.Find(NOTE).TextContent.Trim());
        UnsentText kept = Assert.Single(Unsent.Items);
        Assert.Equal((PLACE, TASK.Name, "Ink", TASK.DescriptionVersion), (kept.Place, kept.Name, kept.Text, kept.Over.Version));
        Assert.Contains("Ink", Assert.Single(_storage.Values).Value, StringComparison.Ordinal);
        AssertFitsAPhone(task);
    }

    [Fact]
    public async Task What_is_typed_after_that_is_stored_with_every_change()
    {
        await Unsent.OpenAsync(ME);
        IRenderedComponent<TaskDescription> task = await TypeAsync("Ink");

        task.Find(TEXT).Input("Ink and colour");

        Assert.Equal("Ink and colour", Assert.Single(Unsent.Items).Text);
    }

    [Fact]
    public async Task Once_the_connection_is_back_the_open_editor_sends_its_text_over_what_its_writer_had_read()
    {
        await Unsent.OpenAsync(ME);
        IRenderedComponent<TaskDescription> task = await TypeAsync("Ink");
        AcceptSaves();

        await task.InvokeAsync(Unsent.SendAsync);

        task.WaitForAssertion(() => Assert.Empty(task.FindAll(NOTE)));
        Assert.Equal(("Ink", TASK.DescriptionVersion, TASK.DescriptionVersion), (Saves[^1].Description, Saves[^1].Over!.Version, Saves[^1].StartedFrom));
        Assert.Empty(Unsent.Items);
        Assert.Empty(_storage.Values);
    }

    [Fact]
    public async Task A_page_opened_again_shows_the_stored_text_without_taking_the_focus_and_sends_it()
    {
        await StoreAsync("Ink");
        _elements.Focused.Clear();

        IRenderedComponent<TaskDescription> task = Show();

        Assert.Equal("Ink", task.Find(TEXT).GetAttribute("value"));
        Assert.Empty(_elements.Focused);
        AcceptSaves();
        await task.InvokeAsync(Unsent.SendAsync);
        task.WaitForAssertion(() => Assert.Empty(task.FindAll(TEXT)));
        Assert.Equal("Ink", Saves[^1].Description);
    }

    [Fact]
    public async Task A_text_whose_page_is_closed_is_sent_all_the_same()
    {
        await StoreAsync("Ink");
        AcceptSaves();

        await Unsent.SendAsync();

        Assert.Equal("Ink", Saves[^1].Description);
        Assert.Empty(Unsent.Items);
    }

    [Fact]
    public async Task Mentions_and_files_need_a_connection_and_formatting_does_not()
    {
        IRenderedComponent<TaskDescription> task = Show();
        await task.EditDescriptionAsync();

        Assert.Equal([$"{TEXT[1..]}-mention-open", $"{TEXT[1..]}-file-pick"], task.FindAll(".editor-bar [data-needs-connection]").Select(button => button.Id));
    }

    [Fact]
    public async Task Closing_the_page_stores_what_was_not_confirmed_by_then()
    {
        await Unsent.OpenAsync(ME);
        TaskCompletionSource<SavedDescription> saving = Server.Hold<ITaskService, SavedDescription>(service => service.DescribeTaskAsync(default!, default));
        IRenderedComponent<TaskDescription> task = Show();
        await task.EditDescriptionAsync();
        task.Find(TEXT).Input("Ink");

        Task leaving = _page.LeaveAsync();

        Assert.Equal("Ink", Assert.Single(Unsent.Items).Text);
        saving.SetResult(new SavedDescription("Ink", "<p>Ink</p>", TASK.DescriptionVersion + 1));
        await leaving;
        Assert.Empty(Unsent.Items);
    }

    [Fact]
    public async Task A_text_Hasana_refuses_stays_with_its_reason_until_it_is_discarded()
    {
        await StoreAsync("Ink");
        RefuseSaves(Refusal.UnknownTask);

        await Unsent.SendAsync();
        await Unsent.SendAsync();

        Assert.Equal(Refusal.UnknownTask, Assert.Single(Unsent.Items).Reason);
        Assert.Single(Saves, save => save.Over is not null);
        await Unsent.DiscardAsync(PLACE);
        Assert.Empty(Unsent.Items);
    }

    [Theory]
    [InlineData("mine", "Ink")]
    [InlineData("newer", "Pencil")]
    public async Task When_someone_else_wrote_meanwhile_the_writer_sees_both_texts_and_picks_one(string picked, string expected)
    {
        await StoreAsync("Ink");
        RefuseSaves(Refusal.DescriptionChangedMeanwhile);
        IRenderedComponent<TaskDescription> task = Show();
        task.WaitForElement($"{NOTE}[role=alert]");
        int version = TASK.DescriptionVersion + 3;
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), TASK with { Description = "Pencil", DescriptionHtml = "<p>Pencil</p>", DescriptionVersion = version });

        task.Find($"{NOTE}-compare").Click();
        Assert.Equal(("Ink", "Pencil"), (task.Find($"{COMPARISON}-mine").GetAttribute("value"), task.Find($"{COMPARISON}-newer").GetAttribute("value")));
        AcceptSaves();
        int before = Saves.Count;
        task.Find($"{COMPARISON}-keep-{picked}").Click();

        task.WaitForAssertion(() => Assert.Equal(expected, task.Find("#task-description-text").TextContent.Trim()));
        Assert.Empty(Unsent.Items);
        if (picked == "mine")
            Assert.Equal(("Ink", version, TASK.DescriptionVersion), (Saves[^1].Description, Saves[^1].Over!.Version, Saves[^1].StartedFrom));
        else
            Assert.Equal(before, Saves.Count);
    }

    [Fact]
    public async Task A_newer_text_can_take_in_words_of_the_older_one()
    {
        await StoreAsync("Ink");
        RefuseSaves(Refusal.DescriptionChangedMeanwhile);
        IRenderedComponent<TaskDescription> task = Show();
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), TASK with { Description = "Pencil", DescriptionVersion = 9 });
        await task.WaitForElement($"{NOTE}-compare").ClickAsync();
        AcceptSaves();

        task.Find($"{COMPARISON}-newer").Input("Pencil and ink");
        task.Find($"{COMPARISON}-keep-newer").Click();

        task.WaitForAssertion(() => Assert.Equal("Pencil and ink", Saves[^1].Description));
        Assert.Empty(Unsent.Items);
    }

    [Fact]
    public async Task Texts_of_somebody_else_are_removed_as_another_person_signs_in()
    {
        await StoreAsync("Ink");

        await Unsent.OpenAsync(ME + 1);

        Assert.Empty(Unsent.Items);
        Assert.Empty(_storage.Values);
    }

    [Fact]
    public async Task A_Private_note_is_sent_over_whatever_stands()
    {
        UnsentPlace note = new(UnsentKind.PrivateNoteText, 7);
        await Unsent.OpenAsync(ME);
        await Unsent.KeepAsync(new UnsentText { Place = note, Name = "Paper", Text = "A4", Over = new WrittenOver { Version = 1 }, Turn = new SaveTurn { EditorId = Guid.NewGuid(), Number = 2 } });
        Server.Answer<IPrivateNoteService, SavedDescription>(service => service.DescribeNoteAsync(default!, default), new SavedDescription("A4", "<p>A4</p>", 5));

        await Unsent.SendAsync();

        PrivateNoteTextForm sent = Assert.Single(Server.Sent<IPrivateNoteService, PrivateNoteTextForm>(service => service.DescribeNoteAsync(default!, default)));
        Assert.Equal((7, "A4"), (sent.NoteId, sent.Description));
        Assert.Empty(Unsent.Items);
    }

    [Fact]
    public async Task A_page_closed_before_its_save_was_answered_sends_the_same_save_again()
    {
        await Unsent.OpenAsync(ME);
        Server.Hold<ITaskService, SavedDescription>(service => service.DescribeTaskAsync(default!, default));
        IRenderedComponent<TaskDescription> task = Show();
        await task.EditDescriptionAsync();
        task.Find(TEXT).Input("Ink");
        _ = _page.LeaveAsync();
        AcceptSaves();

        IUnsentTexts opened = OpenAgain();
        await opened.OpenAsync(ME);
        await opened.SendAsync();

        Assert.Equal(["Ink", "Ink"], Saves.Select(save => save.Description));
        Assert.Equal((Saves[0].Turn.EditorId, Saves[0].Turn.Number), (Saves[1].Turn.EditorId, Saves[1].Turn.Number));
        Assert.Empty(_storage.Values);
    }

    [Fact]
    public async Task Each_text_without_an_answer_has_its_own_number_and_keeps_it()
    {
        await Unsent.OpenAsync(ME);
        IRenderedComponent<TaskDescription> task = await TypeAsync("Ink");
        task.Find(TEXT).Input("Ink and colour");
        _clock.Advance(PAUSE);
        task.WaitForAssertion(() => Assert.Equal(2, Saves.Count));

        await task.InvokeAsync(Unsent.SendAsync);

        Assert.Equal([("Ink", 1), ("Ink and colour", 2), ("Ink and colour", 2)], Saves.Select(save => (save.Description, save.Turn.Number)));
        Assert.Single(Saves.Select(save => save.Turn.EditorId).Distinct());
    }

    [Fact]
    public async Task What_is_typed_on_after_another_tab_sent_the_stored_text_is_saved_too()
    {
        await Unsent.OpenAsync(ME);
        IRenderedComponent<TaskDescription> task = await TypeAsync("Ink");
        task.Find(TEXT).Input("Ink and");
        (int Number, string Text) taken = (0, string.Empty);
        Server.Answer<ITaskService, TaskDescriptionForm, SavedDescription>(service => service.DescribeTaskAsync(default!, default), form =>
        {
            if (form.Turn.Number > taken.Number)
                taken = (form.Turn.Number, form.Description);

            return new SavedDescription(taken.Text, taken.Text, TASK.DescriptionVersion + taken.Number);
        });
        IUnsentTexts other = OpenAgain();
        await other.OpenAsync(ME);
        await other.SendAsync();
        Assert.Equal("Ink and", taken.Text);

        task.Find(TEXT).Input("Ink and colour");
        await task.InvokeAsync(Unsent.SendAsync);

        Assert.Equal("Ink and colour", taken.Text);
        Assert.Empty(_storage.Values);
    }

    [Fact]
    public async Task What_is_typed_after_a_stored_text_was_opened_goes_on_from_its_save_as_another_editor()
    {
        await StoreAsync("Ink");
        IRenderedComponent<TaskDescription> task = Show();
        task.WaitForAssertion(() => Assert.Single(Saves));

        task.Find(TEXT).Input("Ink and colour");
        await task.InvokeAsync(Unsent.SendAsync);

        SaveTurn stored = Saves[0].Turn;
        Assert.NotEqual(stored.EditorId, Saves[^1].Turn.EditorId);
        SaveTurn after = Assert.Single(Saves[^1].Over!.After);
        Assert.Equal((stored.EditorId, stored.Number, TASK.DescriptionVersion), (after.EditorId, after.Number, Saves[^1].Over!.Version));
    }

    [Fact]
    public async Task A_text_opened_and_changed_again_and_again_names_every_editor_it_went_on_from()
    {
        await StoreAsync("Ink");
        Guid first = Assert.Single(Unsent.Items).Turn.EditorId;
        await ReopenAsync("Ink and");
        Guid second = Assert.Single(Unsent.Items).Turn.EditorId;

        await ReopenAsync("Ink and colour");

        UnsentText kept = Assert.Single(Unsent.Items);
        Assert.Equal([first, second], kept.Over.After.Select(turn => turn.EditorId));
        Assert.DoesNotContain(kept.Turn.EditorId, kept.Over.After.Select(turn => turn.EditorId));
    }

    [Fact]
    public async Task A_text_that_was_taken_before_gives_way_to_what_was_written_since()
    {
        await StoreAsync("Ink");
        Server.Answer<ITaskService, SavedDescription>(service => service.DescribeTaskAsync(default!, default),
            new SavedDescription("Pencil", "<p>Pencil</p>", TASK.DescriptionVersion) { IsNewer = true });

        IRenderedComponent<TaskDescription> task = Show();

        task.WaitForAssertion(() => Assert.Equal("Pencil", task.Find("#task-description-text").TextContent.Trim()));
        Assert.Empty(Unsent.Items);
    }

    [Fact]
    public async Task Texts_stored_at_the_same_time_and_by_other_tabs_all_stay()
    {
        IUnsentTexts other = OpenAgain();
        await Unsent.OpenAsync(ME);
        await other.OpenAsync(ME);

        await Task.WhenAll(Unsent.KeepAsync(TextOf(7, "A4")), Unsent.KeepAsync(TextOf(8, "A5")), other.KeepAsync(TextOf(9, "A6")));

        Assert.Equal(3, _storage.Values.Count);
        await Unsent.OpenAsync(ME);
        Assert.Equal(["A4", "A5", "A6"], Unsent.Items.Select(item => item.Text));
    }

    [Fact]
    public async Task A_tab_still_open_for_somebody_else_leaves_the_texts_of_the_person_signed_in()
    {
        IUnsentTexts other = OpenAgain();
        await other.OpenAsync(ME + 1);
        await Unsent.OpenAsync(ME);
        await Unsent.KeepAsync(TextOf(7, "A4"));

        await other.KeepAsync(TextOf(7, "Chalk"));

        await Unsent.OpenAsync(ME);
        Assert.Equal("A4", Assert.Single(Unsent.Items).Text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Refusal.UnknownPrivateNote)]
    public async Task Words_stored_while_older_ones_are_being_sent_stay(Refusal? refusal)
    {
        await Unsent.OpenAsync(ME);
        await Unsent.KeepAsync(TextOf(7, "A4"));
        TaskCompletionSource<SavedDescription> sending = Server.Hold<IPrivateNoteService, SavedDescription>(service => service.DescribeNoteAsync(default!, default));
        Task sent = Unsent.SendAsync();

        IUnsentTexts other = OpenAgain();
        await other.OpenAsync(ME);
        await other.KeepAsync(TextOf(7, "A4 and A5"));
        if (refusal is { } reason)
            sending.SetException(new RefusedException(reason));
        else
            sending.SetResult(new SavedDescription("A4", "<p>A4</p>", 5));

        await sent;

        UnsentText kept = Assert.Single(Unsent.Items);
        Assert.Equal(("A4 and A5", null), (kept.Text, kept.Reason));
    }

    [Fact]
    public async Task A_text_that_fails_does_not_keep_the_others_from_being_sent()
    {
        await Unsent.OpenAsync(ME);
        await Unsent.KeepAsync(TextOf(7, "A4"));
        await Unsent.KeepAsync(TextOf(8, "A5"));
        Server.Answer<IPrivateNoteService, PrivateNoteTextForm, SavedDescription>(service => service.DescribeNoteAsync(default!, default),
            form => form.NoteId == 7 ? throw new RemoteServiceException("Failed", 500) : new SavedDescription(form.Description, string.Empty, 5));

        await Unsent.SendAsync();

        Assert.Equal("A4", Assert.Single(Unsent.Items).Text);
    }

    [Fact]
    public async Task Texts_of_another_version_stay_readable_and_one_that_is_not_stays_stored()
    {
        await Unsent.OpenAsync(ME);
        await Unsent.KeepAsync(TextOf(7, "A4") with { Reason = Refusal.UnknownPrivateNote });
        string key = Assert.Single(_storage.Values).Key;
        _storage.Values[key] = _storage.Values[key].Replace(nameof(Refusal.UnknownPrivateNote), "GoneSince", StringComparison.Ordinal);
        _storage.Values[$"{key}1"] = "{}";

        await Unsent.OpenAsync(ME);

        UnsentText kept = Assert.Single(Unsent.Items);
        Assert.Equal(("A4", null), (kept.Text, kept.Reason));
        Assert.Equal(2, _storage.Values.Count);
        await Unsent.DiscardAsync(kept.Place);
        Assert.Equal("{}", Assert.Single(_storage.Values).Value);
    }

    [Fact]
    public async Task A_stored_copy_is_never_offered_as_the_newer_text()
    {
        await StoreAsync("Ink");
        RefuseSaves(Refusal.DescriptionChangedMeanwhile);
        IRenderedComponent<TaskDescription> task = Show();
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), () =>
        {
            CopyReading.Note(DefaultServerAnswers.POSTED);
            return TASK;
        });
        IElement compare = task.WaitForElement($"{NOTE}-compare");
        Assert.True(compare.HasAttribute("data-needs-connection"));

        await compare.ClickAsync();

        Assert.Empty(task.FindAll($"{COMPARISON}-newer"));
        Assert.Equal(Services.GetRequiredService<IStringLocalizer<Strings>>().Name(Refusal.NoConnection), task.Find($"{COMPARISON} [role=alert]").TextContent.Trim());
    }

    [Fact]
    public async Task A_newer_text_that_could_not_be_read_is_read_once_the_connection_is_back()
    {
        IConnection connection = Services.GetRequiredService<IConnection>();
        await StoreAsync("Ink");
        RefuseSaves(Refusal.DescriptionChangedMeanwhile);
        IRenderedComponent<TaskDescription> task = Show();
        IElement compare = task.WaitForElement($"{NOTE}-compare");
        Server.Refuse<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), Refusal.NoConnection);
        await task.InvokeAsync(connection.Lose);
        await compare.ClickAsync();
        Assert.NotEmpty(task.FindAll($"{COMPARISON} [role=alert]"));
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), TASK with { Description = "Pencil", DescriptionVersion = 9 });

        await task.InvokeAsync(connection.Answer);

        task.WaitForAssertion(() => Assert.Equal("Pencil", task.Find($"{COMPARISON}-newer").GetAttribute("value")));
        Assert.Empty(task.FindAll($"{COMPARISON} [role=alert]"));
    }

    [Fact]
    public async Task A_picked_text_refused_for_no_connection_loses_its_refusal_once_there_is_one_and_is_not_sent_again()
    {
        IConnection connection = Services.GetRequiredService<IConnection>();
        await StoreAsync("Ink");
        RefuseSaves(Refusal.DescriptionChangedMeanwhile);
        IRenderedComponent<TaskDescription> task = Show();
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), TASK with { Description = "Pencil", DescriptionVersion = 9 });
        await task.WaitForElement($"{NOTE}-compare").ClickAsync();
        RefuseSaves(Refusal.NoConnection);
        await task.InvokeAsync(connection.Lose);
        task.Find($"{COMPARISON}-keep-mine").Click();
        task.WaitForAssertion(() => Assert.NotEmpty(task.FindAll($"{COMPARISON} [role=alert]")));

        await task.InvokeAsync(connection.Answer);

        task.WaitForAssertion(() => Assert.Empty(task.FindAll($"{COMPARISON} [role=alert]")));
        Assert.Equal("Ink", task.Find($"{COMPARISON}-mine").GetAttribute("value"));
    }

    private static UnsentText TextOf(long noteId, string text) =>
        new() { Place = new UnsentPlace(UnsentKind.PrivateNoteText, noteId), Name = "Paper", Text = text, Over = new WrittenOver { Version = 1 }, Turn = new SaveTurn { EditorId = Guid.NewGuid(), Number = 1 } };

    /// <summary>The unsent texts as another page of the same browser has them.</summary>
    private IUnsentTexts OpenAgain() => Services.GetRequiredService<IServiceScopeFactory>().CreateScope().ServiceProvider.GetRequiredService<IUnsentTexts>();

    /// <summary>Types <paramref name="text" /> as a description on a page that is then closed.</summary>
    private async Task StoreAsync(string text)
    {
        await Unsent.OpenAsync(ME);
        await (await TypeAsync(text)).InvokeAsync(DisposeComponentsAsync);
        Assert.Equal(text, Assert.Single(Unsent.Items).Text);
        Server.ClearCalls();
    }

    /// <summary>Opens the page on the stored text, types <paramref name="text" /> without a connection and closes it.</summary>
    private async Task ReopenAsync(string text)
    {
        IRenderedComponent<TaskDescription> task = Show();
        task.Find(TEXT).Input(text);
        task.WaitForAssertion(() => Assert.Equal(text, Assert.Single(Unsent.Items).Text));
        await task.InvokeAsync(DisposeComponentsAsync);
    }

    private async Task<IRenderedComponent<TaskDescription>> TypeAsync(string text)
    {
        IRenderedComponent<TaskDescription> task = Show();
        await task.EditDescriptionAsync();
        task.Find(TEXT).Input(text);
        _clock.Advance(PAUSE);
        task.WaitForAssertion(() => Assert.NotEmpty(Unsent.Items));
        return task;
    }

    private IRenderedComponent<TaskDescription> Show() => Render<TaskDescription>(parameters => parameters.Add(description => description.Detail, TASK));

    private void RefuseSaves(Refusal refusal) => Server.Refuse<ITaskService, SavedDescription>(service => service.DescribeTaskAsync(default!, default), refusal);

    private void AcceptSaves() => Server.Answer<ITaskService, TaskDescriptionForm, SavedDescription>(service => service.DescribeTaskAsync(default!, default),
        form => new SavedDescription(form.Description, $"<p>{form.Description}</p>", TASK.DescriptionVersion + 4));
}
