using Bunit;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>How a description saves itself, seen on a task's: after a pause, on leaving it, again after a failure, and beside what others save.</summary>
public sealed class SelfSavingDescriptionTests : LocalisedContextBase
{
    private const string TEXT = "#task-description";
    private const string UNSAVED = "#task-description-unsaved";

    private static readonly TimeSpan PAUSE = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan RETRY = TimeSpan.FromSeconds(5);
    private static readonly TaskDetail TASK = DefaultServerAnswers.SETUP_TASK_DETAIL;

    private readonly StubBrowserDocument _page = new();
    private readonly StubBrowserElements _elements = new();
    private readonly StubBrowserTextArea _textArea = new();
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);
    private int _version = TASK.DescriptionVersion;

    private IReadOnlyList<(string, bool)> Saves => Server.Sent<ITaskService, TaskDescriptionForm>(service => service.DescribeTaskAsync(default!, default))
        .Select(form => (form.Description, form.IsLeaving)).ToList();

    private int LeaveCount => Server.CallsTo<ITaskService>(service => service.LeaveTaskDescriptionAsync(0, default)).Count;

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public SelfSavingDescriptionTests()
    {
        Services.AddSingleton<IBrowserTextArea>(_textArea);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDocument>(_page);
        Services.AddSingleton<TimeProvider>(_clock);
        AcceptSaves();
        Server.Answer<ITaskService>(service => service.LeaveTaskDescriptionAsync(0, default));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task A_description_saves_two_seconds_after_typing_stops_and_nothing_speaks_of_it(string code)
    {
        UseLanguage(code);
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        string before = Said();

        task.Find(TEXT).Input("One");
        _clock.Advance(TimeSpan.FromSeconds(1));
        task.Find(TEXT).Input("One two");
        _clock.Advance(TimeSpan.FromSeconds(1.9));
        Assert.Empty(Saves);
        _clock.Advance(TimeSpan.FromSeconds(0.1));

        task.WaitForAssertion(() => Assert.Equal([("One two", false)], Saves));
        Assert.Equal(before, Said());
        Assert.Equal("One two", task.Find(TEXT).GetAttribute("value"));
        Assert.Empty(task.FindAll("button[type=submit]"));
        _clock.Advance(PAUSE);
        Assert.Single(Saves);
        AssertFitsAPhone(task);

        string Said() => string.Concat(task.FindAll("section .editor-head, section [role=alert], section [role=status]").Select(part => part.TextContent));
    }

    [Fact]
    public async Task Every_opening_of_the_editor_is_an_editing_session_that_names_the_version_it_started_from()
    {
        UseLanguage("en");
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        task.Find(TEXT).Input("One");
        _clock.Advance(PAUSE);
        task.WaitForAssertion(() => Assert.Single(Saves));
        task.Find(TEXT).Input("One two");
        _clock.Advance(PAUSE);
        task.WaitForAssertion(() => Assert.Equal(2, Saves.Count));
        await task.LeaveTextAsync(_textArea, "task-description");

        task.WaitForAssertion(() => Assert.Empty(task.FindAll(TEXT)));
        await task.EditDescriptionAsync();
        task.Find(TEXT).Input("Three");
        _clock.Advance(PAUSE);

        TaskDescriptionForm[] sent = [];
        task.WaitForAssertion(() =>
        {
            sent = Server.Sent<ITaskService, TaskDescriptionForm>(service => service.DescribeTaskAsync(default!, default)).ToArray();
            Assert.Contains(sent, form => form.Description == "Three");
        });
        Assert.Equal(TASK.DescriptionVersion, sent[0].StartedFrom);
        Assert.Equal(sent[0].Turn.EditorId, sent[1].Turn.EditorId);
        Assert.NotEqual(sent[0].Turn.EditorId, sent[^1].Turn.EditorId);
        Assert.True(sent[^1].StartedFrom > sent[0].StartedFrom);
    }

    [Fact]
    public async Task Someone_who_never_stops_typing_is_still_saved_every_ten_seconds()
    {
        IRenderedComponent<TaskDescription> task = await OpenAsync();

        for (int second = 1; second <= 10; second++)
        {
            task.Find(TEXT).Input(new string('a', second));
            _clock.Advance(TimeSpan.FromSeconds(1));
        }

        task.WaitForAssertion(() => Assert.Single(Saves));
    }

    [Fact]
    public async Task Leaving_the_text_saves_what_is_left_and_shows_it_to_read()
    {
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        Assert.Equal(TEXT[1..], _elements.Focused[^1]);
        task.Find(TEXT).Input("Rig the villain");

        await LeaveAsync(task);

        Assert.Equal([("Rig the villain", true)], Saves);
        Assert.Equal(0, LeaveCount);
        Assert.Empty(task.FindAll(TEXT));
        Assert.Equal("Rig the villain", task.Find("#task-description-text").TextContent.Trim());
        Assert.Equal("edit-description", _elements.Focused[^1]);
    }

    [Fact]
    public async Task Leaving_a_text_that_is_saved_already_tells_so_once_and_leaving_one_only_looked_at_tells_nothing()
    {
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        await LeaveAsync(task);
        Assert.Equal(0, LeaveCount);

        await task.EditDescriptionAsync();
        task.Find(TEXT).Input("One");
        _clock.Advance(PAUSE);
        task.WaitForAssertion(() => Assert.Equal([("One", false)], Saves));
        await LeaveAsync(task);
        await task.EditDescriptionAsync();
        await LeaveAsync(task);

        Assert.Single(Saves);
        Assert.Equal(1, LeaveCount);
    }

    [Theory]
    [InlineData("en", "Not saved. Hasana keeps trying, and your words stay here meanwhile.")]
    [InlineData("ar", "لم يُحفظ. يعيد Hasana المحاولة، ويبقى ما كتبته هنا في هذه الأثناء.")]
    public async Task A_save_without_an_answer_says_so_keeps_the_words_and_is_made_again(string code, string words)
    {
        UseLanguage(code);
        FailSaves();
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        task.Find(TEXT).Input("Rig the villain");

        await LeaveAsync(task);

        Assert.Equal(words, task.Find($"{UNSAVED}[role=alert]").TextContent.Trim());
        Assert.Equal("Rig the villain", task.Find(TEXT).GetAttribute("value"));
        AssertFitsAPhone(task);

        AcceptSaves();
        _clock.Advance(RETRY);

        task.WaitForAssertion(() => Assert.Empty(task.FindAll(TEXT)));
        Assert.Equal([("Rig the villain", true), ("Rig the villain", true)], Saves);
        Assert.Empty(task.FindAll(UNSAVED));
    }

    [Fact]
    public async Task Someone_back_in_a_text_that_could_not_be_saved_keeps_the_editor_when_it_is()
    {
        FailSaves();
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        task.Find(TEXT).Input("Rig the villain");
        await LeaveAsync(task);

        await task.Find("section").TriggerEventAsync("onfocusin", new Microsoft.AspNetCore.Components.Web.FocusEventArgs());
        AcceptSaves();
        _clock.Advance(RETRY);

        task.WaitForAssertion(() => Assert.Empty(task.FindAll(UNSAVED)));
        Assert.Equal("Rig the villain", task.Find(TEXT).GetAttribute("value"));
        Assert.Equal(("Rig the villain", false), Saves[^1]);
    }

    [Theory]
    [InlineData("en", "Not saved. The description is too long. Shorten it.")]
    [InlineData("ar", "لم يُحفظ. الوصف طويل جدًا. اختصره.")]
    public async Task A_refused_save_says_why_and_is_made_again_once_the_words_change(string code, string words)
    {
        UseLanguage(code);
        Server.Refuse<ITaskService, SavedDescription>(service => service.DescribeTaskAsync(default!, default), Refusal.DescriptionTooLong);
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        task.Find(TEXT).Input("Too long");
        _clock.Advance(PAUSE);
        task.WaitForAssertion(() => Assert.Equal(words, task.Find(UNSAVED).TextContent.Trim()));
        _clock.Advance(RETRY);
        Assert.Single(Saves);

        AcceptSaves();
        await task.Find(TEXT).InputAsync("Short");
        _clock.Advance(PAUSE);

        task.WaitForAssertion(() => Assert.Empty(task.FindAll(UNSAVED)));
        Assert.Equal(("Short", false), Saves[^1]);
    }

    [Theory]
    [InlineData("en", "Leave without saving?")]
    [InlineData("ar", "المغادرة دون حفظ؟")]
    public async Task Going_to_another_page_saves_first_and_asks_only_when_that_fails(string code, string asks)
    {
        UseLanguage(code);
        FailSaves();
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        task.Find(TEXT).Input("Rig the villain");

        await task.InvokeAsync(() => Navigation.NavigateTo("/projects"));

        Assert.DoesNotContain("/projects", Navigation.Uri);
        Assert.Equal(["task-description-leave-dialog"], _elements.OpenedDialogs);
        Assert.Equal(asks, task.Find("#task-description-leave-dialog-title").TextContent);

        AcceptSaves();
        await task.InvokeAsync(() => Navigation.NavigateTo("/projects"));

        Assert.EndsWith("/projects", Navigation.Uri);
        Assert.Single(_elements.OpenedDialogs);
        Assert.Equal(("Rig the villain", true), Saves[^1]);
    }

    [Theory]
    [InlineData(false, 10, false)]
    [InlineData(true, 10, true)]
    [InlineData(false, 40_000, true)]
    public async Task The_browser_asks_before_the_page_closes_when_the_words_could_be_lost(bool isFailing, int length, bool isAsked)
    {
        if (isFailing)
            FailSaves();

        IRenderedComponent<TaskDescription> task = await OpenAsync();
        task.Find(TEXT).Input(new string('a', length));
        if (isFailing)
            _clock.Advance(PAUSE);

        task.WaitForAssertion(() => Assert.Equal(isAsked, task.FindComponents<Microsoft.AspNetCore.Components.Routing.NavigationLock>().Any(held => held.Instance.ConfirmExternalNavigation)));
    }

    [Fact]
    public async Task Someone_who_keeps_editing_is_back_in_the_text()
    {
        FailSaves();
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        task.Find(TEXT).Input("Rig the villain");
        await LeaveAsync(task);
        await task.InvokeAsync(() => Navigation.NavigateTo("/projects"));
        _elements.Focused.Clear();

        await task.Find("#task-description-leave-stay").ClickAsync();
        AcceptSaves();
        _clock.Advance(RETRY);

        task.WaitForAssertion(() => Assert.Empty(task.FindAll(UNSAVED)));
        Assert.Equal(["task-description"], _elements.Focused);
        Assert.Equal("Rig the villain", task.Find(TEXT).GetAttribute("value"));
    }

    [Fact]
    public async Task Hiding_the_page_saves_and_closing_it_tells_that_the_writer_left()
    {
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        task.Find(TEXT).Input("One");
        await task.InvokeAsync(_page.HideAsync);
        Assert.Equal([("One", false)], Saves);

        await task.InvokeAsync(_page.LeaveAsync);
        Assert.Equal(1, LeaveCount);

        task.Find(TEXT).Input("One two");
        await task.InvokeAsync(_page.LeaveAsync);
        Assert.Equal(("One two", true), Saves[^1]);
    }

    [Fact]
    public async Task A_description_taken_off_the_page_is_saved_and_left_and_no_longer_listens_to_the_page()
    {
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        task.Find(TEXT).Input("Almost");

        await DisposeComponentsAsync();

        Assert.Equal([("Almost", true)], Saves);
        Assert.Equal(0, _page.Watchers);
    }

    [Fact]
    public async Task What_others_save_shows_in_an_editor_nobody_types_in_and_not_under_someone_who_does()
    {
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        Read(task, Of("Rig the villain", ++_version));
        Assert.Equal("Rig the villain", task.Find(TEXT).GetAttribute("value"));

        task.Find(TEXT).Input("Rig the sidekick");
        Read(task, Of("Rig nobody", ++_version));
        Assert.Equal("Rig the sidekick", task.Find(TEXT).GetAttribute("value"));

        _clock.Advance(PAUSE);
        task.WaitForAssertion(() => Assert.Equal([("Rig the sidekick", false)], Saves));
        Assert.Equal("Rig the sidekick", task.Find(TEXT).GetAttribute("value"));
    }

    [Fact]
    public async Task A_save_of_words_typed_before_a_newer_version_came_names_the_version_they_were_started_from()
    {
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        task.Find(TEXT).Input("Rig the sidekick");
        Read(task, Of("Rig nobody", ++_version));

        _clock.Advance(PAUSE);

        task.WaitForAssertion(() => Assert.Equal(TASK.DescriptionVersion,
            Assert.Single(Server.Sent<ITaskService, TaskDescriptionForm>(service => service.DescribeTaskAsync(default!, default))).StartedFrom));
    }

    [Fact]
    public async Task What_others_saved_after_a_save_that_is_on_its_way_shows_once_it_is_answered()
    {
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        TaskCompletionSource<SavedDescription> saving = Server.HoldNext<ITaskService, SavedDescription>(service => service.DescribeTaskAsync(default!, default));
        task.Find(TEXT).Input("Mine");
        _clock.Advance(PAUSE);
        task.WaitForAssertion(() => Assert.Single(Saves));
        Read(task, Of("Theirs", _version + 2));
        Assert.Equal("Mine", task.Find(TEXT).GetAttribute("value"));

        saving.SetResult(new SavedDescription("Mine", "<p>Mine</p>", _version + 1));

        task.WaitForAssertion(() => Assert.Equal("Theirs", task.Find(TEXT).GetAttribute("value")));
    }

    [Fact]
    public async Task What_is_typed_while_a_save_is_on_its_way_stays_and_is_saved_next()
    {
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        TaskCompletionSource<SavedDescription> saving = Server.HoldNext<ITaskService, SavedDescription>(service => service.DescribeTaskAsync(default!, default));
        task.Find(TEXT).Input("Rig it");
        _clock.Advance(PAUSE);
        task.WaitForAssertion(() => Assert.Single(Saves));
        await task.Find(TEXT).InputAsync("Rig it today");
        _clock.Advance(PAUSE);
        Assert.Single(Saves);

        saving.SetResult(new SavedDescription("Rig it", "<p>Rig it</p>", ++_version));

        task.WaitForAssertion(() => Assert.Equal([("Rig it", false), ("Rig it today", false)], Saves));
        Assert.Equal("Rig it today", task.Find(TEXT).GetAttribute("value"));
    }

    [Fact]
    public async Task An_older_read_that_arrives_after_a_save_does_not_bring_the_old_words_back()
    {
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        task.Find(TEXT).Input("Rig the villain");
        _clock.Advance(PAUSE);
        task.WaitForAssertion(() => Assert.Single(Saves));

        Read(task, Of(TASK.Description, TASK.DescriptionVersion));

        Assert.Equal("Rig the villain", task.Find(TEXT).GetAttribute("value"));
    }

    [Fact]
    public async Task A_mention_named_anew_changes_no_word_of_an_open_text()
    {
        TaskDetail opened = TASK with { Description = "[Old](hasana:task/7)" };
        IRenderedComponent<TaskDescription> task = Show(opened);
        await task.EditDescriptionAsync();

        task.Render(parameters => parameters.Add(description => description.Detail, opened with { Description = "[New](hasana:task/7)" }));
        _clock.Advance(PAUSE);

        Assert.Equal("[Old](hasana:task/7)", task.Find(TEXT).GetAttribute("value"));
        Assert.Empty(Saves);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Someone_who_may_not_change_the_task_reads_plain_text(string code)
    {
        UseLanguage(code);
        IRenderedComponent<TaskDescription> task = Show(TASK with { CanEdit = false });

        Assert.Contains("<strong>hero</strong>", task.Find("#task-description-text").InnerHtml);
        Assert.Null(task.Find("section").GetAttribute("data-edit-by"));
        Assert.Empty(task.FindAll("button, textarea"));
        AssertFitsAPhone(task);
    }

    [Fact]
    public async Task Losing_the_right_to_write_closes_a_saved_text_and_keeps_words_that_are_not()
    {
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        task.Render(parameters => parameters.Add(description => description.Detail, TASK with { CanEdit = false }));
        Assert.Empty(task.FindAll(TEXT));

        task.Render(parameters => parameters.Add(description => description.Detail, TASK));
        await task.EditDescriptionAsync();
        task.Find(TEXT).Input("Rig the villain");
        task.Render(parameters => parameters.Add(description => description.Detail, TASK with { CanEdit = false }));

        Assert.Equal("Rig the villain", task.Find(TEXT).GetAttribute("value"));
    }

    [Fact]
    public async Task Undoing_what_an_unanswered_save_sent_is_saved_too()
    {
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        FailSaves();
        task.Find(TEXT).Input("AB");
        _clock.Advance(PAUSE);
        await task.WaitForAssertionAsync(() => Assert.Single(task.FindAll(UNSAVED)));

        AcceptSaves();
        await task.Find(TEXT).InputAsync(TASK.Description);
        _clock.Advance(PAUSE);

        await task.WaitForAssertionAsync(() => Assert.Empty(task.FindAll(UNSAVED)));
        Assert.Equal([("AB", false), (TASK.Description, false)], Saves);
    }

    [Fact]
    public async Task Undoing_while_a_save_that_fails_is_on_its_way_is_saved_after_it()
    {
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        TaskCompletionSource<SavedDescription> saving = Server.HoldNext<ITaskService, SavedDescription>(service => service.DescribeTaskAsync(default!, default));
        task.Find(TEXT).Input("AB");
        _clock.Advance(PAUSE);
        await task.WaitForAssertionAsync(() => Assert.Single(Saves));
        await task.Find(TEXT).InputAsync(TASK.Description);

        saving.SetException(new HttpRequestException());
        await task.WaitForAssertionAsync(() => Assert.Single(task.FindAll(UNSAVED)));
        _clock.Advance(RETRY);

        await task.WaitForAssertionAsync(() => Assert.Empty(task.FindAll(UNSAVED)));
        Assert.Equal((TASK.Description, false), Saves[^1]);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task Once_a_save_succeeds_while_the_person_is_asked_they_go_where_they_wanted(string code)
    {
        UseLanguage(code);
        FailSaves();
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        task.Find(TEXT).Input("Rig the villain");
        await task.InvokeAsync(() => Navigation.NavigateTo("/projects"));
        Assert.DoesNotContain("/projects", Navigation.Uri);

        AcceptSaves();
        _clock.Advance(RETRY);

        await task.WaitForAssertionAsync(() => Assert.EndsWith("/projects", Navigation.Uri));
        Assert.Equal(["task-description-leave-dialog"], _elements.ClosedDialogs);
    }

    [Fact]
    public async Task Closing_the_question_keeps_the_person_where_they_are_once_the_words_are_saved()
    {
        FailSaves();
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        task.Find(TEXT).Input("Rig the villain");
        await task.InvokeAsync(() => Navigation.NavigateTo("/projects"));

        await task.Find("#task-description-leave-dialog").TriggerEventAsync("onclose", EventArgs.Empty);
        AcceptSaves();
        _clock.Advance(RETRY);

        await task.WaitForAssertionAsync(() => Assert.Empty(task.FindAll(UNSAVED)));
        Assert.DoesNotContain("/projects", Navigation.Uri);
        Assert.Equal("Rig the villain", task.Find(TEXT).GetAttribute("value"));
    }

    [Fact]
    public async Task Keystrokes_the_editor_has_not_handed_over_are_saved_before_going_to_another_page()
    {
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        _textArea.Unflushed = () => task.Find(TEXT).InputAsync("Last words");

        await task.InvokeAsync(() => Navigation.NavigateTo("/projects"));

        await task.WaitForAssertionAsync(() => Assert.EndsWith("/projects", Navigation.Uri));
        Assert.Equal([("Last words", true)], Saves);
    }

    [Fact]
    public async Task Keystrokes_the_editor_has_not_handed_over_stay_when_others_save()
    {
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        _textArea.Unflushed = () => task.Find(TEXT).InputAsync("Last words");

        Read(task, Of("Theirs", ++_version));

        await task.WaitForAssertionAsync(() => Assert.Equal("Last words", task.Find(TEXT).GetAttribute("value")));
        _clock.Advance(PAUSE);
        await task.WaitForAssertionAsync(() => Assert.Equal([("Last words", false)], Saves));
    }

    [Fact]
    public async Task A_save_sent_as_the_page_closes_is_numbered_after_the_one_still_on_its_way()
    {
        IRenderedComponent<TaskDescription> task = await OpenAsync();
        TaskCompletionSource<SavedDescription> saving = Server.HoldNext<ITaskService, SavedDescription>(service => service.DescribeTaskAsync(default!, default));
        task.Find(TEXT).Input("One");
        _clock.Advance(PAUSE);
        await task.WaitForAssertionAsync(() => Assert.Single(Saves));
        await task.Find(TEXT).InputAsync("One two");

        await task.InvokeAsync(_page.LeaveAsync);
        saving.SetResult(Of("One two", _version));

        List<TaskDescriptionForm> sent = Server.Sent<ITaskService, TaskDescriptionForm>(service => service.DescribeTaskAsync(default!, default)).ToList();
        Assert.Equal([("One", 1), ("One two", 2)], sent.Select(form => (form.Description, form.Turn.Number)));
        Assert.Single(sent.Select(form => form.Turn.EditorId).Distinct());
        Assert.NotEqual(Guid.Empty, sent[0].Turn.EditorId);
    }

    private void AcceptSaves() => Server.Answer<ITaskService, TaskDescriptionForm, SavedDescription>(service => service.DescribeTaskAsync(default!, default),
        form => Of(form.Description, ++_version));

    private void FailSaves() => Server.Fault<ITaskService, SavedDescription>(service => service.DescribeTaskAsync(default!, default), new HttpRequestException());

    private async Task<IRenderedComponent<TaskDescription>> OpenAsync()
    {
        IRenderedComponent<TaskDescription> task = Show(TASK);
        await task.EditDescriptionAsync();
        return task;
    }

    private IRenderedComponent<TaskDescription> Show(TaskDetail task) => Render<TaskDescription>(parameters => parameters.Add(description => description.Detail, task));

    private static SavedDescription Of(string text, int version) => new(text, $"<p>{text}</p>", version);

    /// <summary>Has the page read the task again, with <paramref name="saved" /> as its description.</summary>
    private static void Read(IRenderedComponent<TaskDescription> task, SavedDescription saved) => task.Render(parameters => parameters
        .Add(description => description.Detail, TASK with { Description = saved.Description, DescriptionHtml = saved.DescriptionHtml, DescriptionVersion = saved.Version }));

    private Task LeaveAsync(IRenderedComponent<TaskDescription> task) => task.LeaveTextAsync(_textArea, TEXT[1..]);
}
