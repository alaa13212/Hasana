using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Refusals;
using Microsoft.AspNetCore.Components;
using Hasana.Application.Comments;
using Hasana.Application.Drafts;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Tasks;
using Hasana.Domain.Drafts;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What the Task pane, the comment composer and the Home page do with the person's drafts.</summary>
public sealed class DraftScreenTests : LocalisedContextBase
{
    private const string DESCRIPTION = "#task-description";
    private const string COMMENT = "#comment-body";
    private const string SAVED = "Rig the **hero**";

    private static readonly TimeSpan PAUSE = TimeSpan.FromSeconds(2);

    private static LiveItem MyDrafts => new(LiveItemKind.Drafts, DefaultServerAnswers.ADMIN.Id);

    private readonly StubChangeFeed _changes = new();
    private readonly StubBrowserDocument _page = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));

    private IReadOnlyList<SaveDraftForm> Saves => Server.Sent<IDraftService, SaveDraftForm>(service => service.SaveDraftAsync(default!, default));

    public DraftScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(_changes);
        Services.AddSingleton<IBrowserDocument>(_page);
        Services.AddSingleton<TimeProvider>(_clock);
    }

    [Theory]
    [InlineData("en", "Draft saved. Only you can see it.", "Discard draft")]
    [InlineData("ar", "حُفظت المسودة، ولا يراها غيرك.", "تجاهل المسودة")]
    public void A_description_draft_is_back_in_the_editor_and_is_discarded_only_after_the_person_confirms(string code, string kept, string discard)
    {
        UseLanguage(code);
        Keep(Description("Half a thought"));

        IRenderedComponent<TaskPane> pane = ShowPane();

        Assert.Equal("Half a thought", ValueOf(pane, DESCRIPTION));
        Assert.Contains(kept, pane.Find("#description-draft").TextContent);
        Assert.Equal(discard, pane.Find("#description-draft-discard").TextContent.Trim());
        Assert.Empty(pane.FindAll("#task-description-changed"));
        Assert.Empty(Discards());

        pane.Find("#description-draft-discard-confirm").Click();

        Assert.Equal(DraftKind.Description, Assert.Single(Discards()).Kind);
        Assert.Equal(SAVED, ValueOf(pane, DESCRIPTION));
        Assert.Empty(pane.FindAll("#description-draft"));
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "This task was closed after you started this draft.", "The description changed after you started this draft.")]
    [InlineData("ar", "أُغلقت هذه المهمة بعد أن بدأت هذه المسودة.", "تغيّر الوصف بعد أن بدأت هذه المسودة.")]
    public void A_draft_of_a_description_that_changed_on_a_task_that_closed_says_both_above_the_editor(string code, string closed, string changed)
    {
        UseLanguage(code);
        Keep(Description("Half a thought") with { IsDescriptionChanged = true, IsTaskClosedSince = true });

        IRenderedComponent<TaskPane> pane = ShowPane();

        Assert.Equal(closed, pane.Find("#task-draft-closed").TextContent.Trim());
        Assert.StartsWith(changed, pane.Find("#task-description-changed p").TextContent);
        Assert.Contains("hero", pane.Find("#task-description-changed .task-description").TextContent);
        Assert.Equal("Half a thought", ValueOf(pane, DESCRIPTION));
    }

    [Fact]
    public void Typing_saves_one_draft_after_a_pause_and_an_untouched_editor_saves_none()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.EditDescription();
        _clock.Advance(PAUSE);
        Assert.Empty(Saves);

        pane.Find(DESCRIPTION).Input("One");
        _clock.Advance(TimeSpan.FromSeconds(1));
        pane.Find(DESCRIPTION).Input("One two");
        Assert.Empty(Saves);
        _clock.Advance(PAUSE);

        pane.WaitForAssertion(() => Assert.Equal(("One two", DraftKind.Description, 0L), Saved(Assert.Single(Saves))));
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("#description-draft")));
        _clock.Advance(PAUSE);
        Assert.Single(Saves);
    }

    [Fact]
    public void Someone_who_never_stops_typing_is_still_saved_every_ten_seconds()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.EditDescription();

        for (int second = 1; second <= 10; second++)
        {
            pane.Find(DESCRIPTION).Input(new string('a', second));
            _clock.Advance(TimeSpan.FromSeconds(1));
        }

        pane.WaitForAssertion(() => Assert.Single(Saves));
    }

    [Fact]
    public async Task Closing_the_editor_saves_what_was_not_saved_yet()
    {
        UseLanguage("en");
        IRenderedComponent<CommentComposer> composer = ShowComposer();
        composer.Find(COMMENT).Input("Almost");

        await DisposeComponentsAsync();

        Assert.Equal("Almost", Assert.Single(Saves).Text);
    }

    [Fact]
    public void Saving_the_description_leaves_no_autosave_behind()
    {
        UseLanguage("en");
        Server.Answer<ITaskService>(service => service.DescribeTaskAsync(default!, default));
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.EditDescription();
        pane.Find(DESCRIPTION).Input("Done");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { Description = "Done" });

        pane.Find("#task-form").Submit();
        _clock.Advance(PAUSE);

        Assert.Empty(Saves);
        Assert.Empty(pane.FindAll("#description-draft"));
    }

    [Fact]
    public async Task A_change_from_another_tab_reaches_an_untouched_editor_and_not_one_being_typed_in()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = ShowPane();

        Keep(Description("From the phone"));
        await pane.InvokeAsync(() => _changes.RaiseAsync(MyDrafts));
        Assert.Equal("From the phone", ValueOf(pane, DESCRIPTION));

        pane.Find(DESCRIPTION).Input("Typing here");
        Keep(Description("From the phone again") with { Version = 2 });
        await pane.InvokeAsync(() => _changes.RaiseAsync(MyDrafts));
        Assert.Equal("Typing here", ValueOf(pane, DESCRIPTION));
    }

    [Fact]
    public async Task A_draft_thrown_away_elsewhere_leaves_an_untouched_editor()
    {
        UseLanguage("en");
        Keep(Description("Half a thought"));
        IRenderedComponent<TaskPane> pane = ShowPane();

        Server.Answer<IDraftService, FoundDraft>(service => service.GetDraftAsync(default!, default), new FoundDraft(null));
        await pane.InvokeAsync(() => _changes.RaiseAsync(MyDrafts));
        _clock.Advance(PAUSE);

        Assert.Equal(SAVED, ValueOf(pane, DESCRIPTION));
        Assert.Empty(pane.FindAll("#description-draft"));
        Assert.Empty(Saves);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void A_comment_draft_is_back_with_its_file_and_link_and_discarding_empties_the_composer(string code)
    {
        UseLanguage(code);
        Keep(Comment("Look at this"));

        IRenderedComponent<CommentComposer> composer = ShowComposer();

        Assert.Equal("Look at this", ValueOf(composer, COMMENT));
        Assert.Contains("sketch.png", composer.Find("#comment-file-7").TextContent);
        Assert.Contains("Brief", composer.Find("#comment-files").TextContent);

        composer.Find("#comment-draft-discard-confirm").Click();

        Assert.Equal(DraftKind.Comment, Assert.Single(Discards()).Kind);
        Assert.Equal(string.Empty, ValueOf(composer, COMMENT));
        Assert.Empty(composer.FindAll("#comment-files"));
        AssertFitsAPhone(composer);
    }

    [Theory]
    [InlineData("en", "This task was closed after you started this draft.")]
    [InlineData("ar", "أُغلقت هذه المهمة بعد أن بدأت هذه المسودة.")]
    public void A_comment_draft_on_a_task_that_closed_says_so(string code, string closed)
    {
        UseLanguage(code);
        Keep(Comment("Nearly") with { IsTaskClosedSince = true });

        IRenderedComponent<CommentComposer> composer = ShowComposer();

        Assert.Equal(closed, composer.Find("#comment-draft-closed").TextContent.Trim());
    }

    [Fact]
    public async Task A_late_answer_about_another_tab_does_not_replace_what_was_typed_and_saved_meanwhile()
    {
        UseLanguage("en");
        IRenderedComponent<CommentComposer> composer = ShowComposer();
        TaskCompletionSource<FoundDraft> late = Server.HoldNext<IDraftService, FoundDraft>(service => service.GetDraftAsync(default!, default));
        Task update = composer.InvokeAsync(() => _changes.RaiseAsync(MyDrafts));

        composer.Find(COMMENT).Input("Newer");
        _clock.Advance(PAUSE);
        composer.WaitForAssertion(() => Assert.Single(Saves));
        late.SetResult(new FoundDraft(Comment("Older")));
        await update;

        Assert.Equal("Newer", ValueOf(composer, COMMENT));
    }

    [Fact]
    public async Task Hearing_of_its_own_save_leaves_the_typed_words_as_they_are_though_the_server_names_them_otherwise()
    {
        UseLanguage("en");
        Server.Answer<IDraftService, long>(service => service.SaveDraftAsync(default!, default), 1);
        IRenderedComponent<CommentComposer> composer = ShowComposer();
        composer.Find(COMMENT).Input("[mine](hasana:task/7)");
        _clock.Advance(PAUSE);
        composer.WaitForAssertion(() => Assert.Single(Saves));
        Keep(Comment("[Its name](hasana:task/7)"));

        await composer.InvokeAsync(() => _changes.RaiseAsync(MyDrafts));

        Assert.Equal("[mine](hasana:task/7)", ValueOf(composer, COMMENT));
    }

    [Fact]
    public void Posting_a_comment_leaves_no_autosave_behind()
    {
        UseLanguage("en");
        Server.Answer<ICommentService, long>(service => service.AddCommentAsync(default!, default), 1);
        IRenderedComponent<CommentComposer> composer = ShowComposer();
        composer.Find(COMMENT).Input("Here");

        composer.Find("#comment-form").Submit();
        _clock.Advance(PAUSE);

        Assert.Empty(Saves);
        Assert.Equal(string.Empty, ValueOf(composer, COMMENT));
    }

    [Theory]
    [InlineData("en", "Drafts", "Description", "Comment", "Attachments: 2", "Discard draft")]
    [InlineData("ar", "المسودات", "الوصف", "تعليق", "المرفقات: 2", "تجاهل المسودة")]
    public void The_home_page_lists_drafts_with_a_link_to_each_task_and_a_way_to_discard_it(string code, string heading, string description, string comment, string files, string discard)
    {
        UseLanguage(code);
        Server.Answer<IDraftService, IReadOnlyList<DraftSummary>>(service => service.GetMyDraftsAsync(default),
        [
            new DraftSummary(21, "Set up the rig", DraftKind.Description, "Half a thought", 0, _clock.GetUtcNow()),
            new DraftSummary(22, "Paint it", DraftKind.Comment, string.Empty, 2, _clock.GetUtcNow()),
        ]);

        IRenderedComponent<Home> home = ShowHome();

        Assert.Equal(heading, home.Find("#drafts h2").TextContent.Trim());
        IElement first = home.Find("#draft-21-description");
        Assert.Equal("/?task=21", first.QuerySelector("a")!.GetAttribute("href"));
        Assert.Contains("Half a thought", first.TextContent);
        Assert.Contains(description, first.TextContent);
        Assert.Contains(comment, home.Find("#draft-22-comment").TextContent);
        Assert.Contains(files, home.Find("#draft-22-comment").TextContent);
        Assert.Equal(discard, home.Find("#discard-22-comment").TextContent.Trim());
        AssertFitsAPhone(home);

        home.Find("#discard-22-comment-confirm").Click();

        DraftQuery sent = Assert.Single(Discards());
        Assert.Equal((22L, DraftKind.Comment), (sent.TaskId, sent.Kind));
    }

    [Theory]
    [InlineData("en", "No drafts. Text you have not saved or posted yet is kept here.")]
    [InlineData("ar", "لا مسودات. ما تكتبه ولم تحفظه أو تنشره بعد يبقى هنا.")]
    public void The_home_page_says_where_unsent_text_goes_when_there_is_none(string code, string empty)
    {
        UseLanguage(code);

        IRenderedComponent<Home> home = ShowHome();

        Assert.Equal(empty, home.Find("#drafts p").TextContent.Trim());
    }

    [Fact]
    public void An_autosave_that_times_out_is_tried_again_and_does_not_block_posting()
    {
        UseLanguage("en");
        Server.Answer<ICommentService, long>(service => service.AddCommentAsync(default!, default), 1);
        TaskCompletionSource<long> slow = Server.HoldNext<IDraftService, long>(service => service.SaveDraftAsync(default!, default));
        IRenderedComponent<CommentComposer> composer = ShowComposer();
        composer.Find(COMMENT).Input("Here");
        _clock.Advance(PAUSE);

        slow.SetException(new TaskCanceledException());
        composer.WaitForAssertion(() =>
        {
            _clock.Advance(TimeSpan.FromSeconds(6));
            Assert.Equal(2, Saves.Count);
        });
        composer.Find("#comment-form").Submit();

        composer.WaitForAssertion(() => Assert.Equal(string.Empty, ValueOf(composer, COMMENT)));
        Assert.Single(Server.Sent<ICommentService, NewCommentForm>(service => service.AddCommentAsync(default!, default)));
    }

    [Fact]
    public void An_editor_takes_no_typing_until_the_stored_draft_is_in()
    {
        UseLanguage("en");
        TaskCompletionSource<FoundDraft> slow = Server.Hold<IDraftService, FoundDraft>(service => service.GetDraftAsync(default!, default));

        IRenderedComponent<TaskPane> pane = ShowPane();
        Assert.True(IsLocked(pane, COMMENT));
        Assert.True(pane.Find("#edit-description").HasAttribute("disabled"));
        slow.SetResult(new FoundDraft(null));

        pane.WaitForAssertion(() => Assert.False(IsLocked(pane, COMMENT)));
        pane.EditDescription();
        Assert.False(IsLocked(pane, DESCRIPTION));
    }

    [Theory]
    [InlineData("en", COMMENT, "Your saved draft could not be loaded")]
    [InlineData("ar", COMMENT, "تعذّر تحميل مسودتك المحفوظة")]
    [InlineData("en", DESCRIPTION, "Your saved draft could not be loaded")]
    [InlineData("ar", DESCRIPTION, "تعذّر تحميل مسودتك المحفوظة")]
    public async Task A_draft_that_cannot_be_read_is_not_written_over_and_the_person_is_told(string code, string editor, string note)
    {
        UseLanguage(code);
        TaskCompletionSource<FoundDraft> failing = Server.Hold<IDraftService, FoundDraft>(service => service.GetDraftAsync(default!, default));
        IRenderedComponent<TaskPane> pane = ShowPane();
        failing.SetException(new HttpRequestException());
        pane.WaitForAssertion(() => Assert.False(IsLocked(pane, editor)));

        pane.Find(editor).Input("Unsure");
        await pane.InvokeAsync(() => { });
        _clock.Advance(PAUSE);

        Assert.Contains(note, pane.Markup);
        Assert.Empty(Saves);
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "This draft is not being kept. The comment is longer than 20000 characters.")]
    [InlineData("ar", "لا تُحفظ هذه المسودة.")]
    public void A_refused_autosave_says_why(string code, string words)
    {
        UseLanguage(code);
        Server.Refuse<IDraftService>(service => service.SaveDraftAsync(default!, default), Refusal.CommentTooLong);
        IRenderedComponent<CommentComposer> composer = ShowComposer();

        composer.Find(COMMENT).Input("Long");
        _clock.Advance(PAUSE);

        composer.WaitForAssertion(() => Assert.Contains(words, composer.Find("#comment-draft").TextContent));
        Assert.DoesNotContain("Draft saved", composer.Markup);
        AssertFitsAPhone(composer);
    }

    [Fact]
    public void Autosave_goes_on_when_the_task_cannot_be_read_after_saving_the_description()
    {
        UseLanguage("en");
        Server.Answer<ITaskService>(service => service.DescribeTaskAsync(default!, default));
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.EditDescription();
        pane.Find(DESCRIPTION).Input("Done");
        TaskCompletionSource<TaskDetail> failing = Server.HoldNext<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
        failing.SetException(new HttpRequestException());

        _ = Record.Exception(() => pane.Find("#task-form").Submit());
        pane.Find(DESCRIPTION).Input("Done and more");

        pane.WaitForAssertion(() =>
        {
            _clock.Advance(PAUSE);
            Assert.Equal("Done and more", Assert.Single(Saves).Text);
        });
    }

    [Fact]
    public async Task Text_typed_after_a_draft_was_removed_elsewhere_is_kept_as_a_new_one_and_the_old_text_stays_removed()
    {
        UseLanguage("en");
        Keep(Comment("Old"));
        IRenderedComponent<CommentComposer> composer = ShowComposer();
        composer.Find(COMMENT).Input("Old and unsaved");
        Server.Answer<IDraftService, FoundDraft>(service => service.GetDraftAsync(default!, default), new FoundDraft(null));

        await composer.InvokeAsync(() => _changes.RaiseAsync(MyDrafts));
        _clock.Advance(PAUSE);
        Assert.Empty(Saves);
        composer.Find(COMMENT).Input("Old and unsaved, then new");
        _clock.Advance(PAUSE);

        composer.WaitForAssertion(() => Assert.Equal(("Old and unsaved, then new", DraftKind.Comment, 0L), Saved(Assert.Single(Saves))));
    }

    [Fact]
    public void Text_typed_while_a_save_of_a_removed_draft_is_on_its_way_is_kept_as_a_new_one()
    {
        UseLanguage("en");
        Keep(Comment("Old"));
        IRenderedComponent<CommentComposer> composer = ShowComposer();
        TaskCompletionSource<long> gone = Server.HoldNext<IDraftService, long>(service => service.SaveDraftAsync(default!, default));
        composer.Find(COMMENT).Input("Older");
        _clock.Advance(PAUSE);
        composer.Find(COMMENT).Input("Older and newer");

        gone.SetException(new RefusedException(Refusal.DraftGone));

        composer.WaitForAssertion(() =>
        {
            _clock.Advance(PAUSE);
            Assert.Equal(("Older and newer", DraftKind.Comment, 0L), Saved(Saves[^1]));
        });
    }

    [Fact]
    public async Task Hiding_the_page_saves_at_once_and_a_closed_editor_stops_listening()
    {
        UseLanguage("en");
        IRenderedComponent<CommentComposer> composer = ShowComposer();
        composer.Find(COMMENT).Input("Leaving");

        await composer.InvokeAsync(_page.HideAsync);

        Assert.Equal("Leaving", Assert.Single(Saves).Text);
        await DisposeComponentsAsync();
        Assert.Equal(0, _page.Watchers);
    }

    [Theory]
    [InlineData("en", "Pictures you pasted stay on the task")]
    [InlineData("ar", "تبقى الصور التي ألصقتها في المهمة")]
    public void Discarding_a_description_draft_does_not_speak_of_removing_files(string code, string words)
    {
        UseLanguage(code);
        Keep(Description("Half a thought"));
        Server.Answer<IDraftService, IReadOnlyList<DraftSummary>>(service => service.GetMyDraftsAsync(default),
            [new DraftSummary(DefaultServerAnswers.SETUP_TASK, "Set up the rig", DraftKind.Description, "Half a thought", 0, _clock.GetUtcNow())]);

        IRenderedComponent<TaskPane> pane = ShowPane();
        IRenderedComponent<Home> home = ShowHome();

        Assert.Contains(words, pane.Find("#description-draft-discard-dialog").TextContent);
        Assert.Contains(words, home.Find($"#discard-{DefaultServerAnswers.SETUP_TASK}-description-dialog").TextContent);
    }

    [Fact]
    public void A_home_draft_link_opens_its_task_again_after_another_was_opened_in_the_pane()
    {
        UseLanguage("en");
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(Home.PathOf(DefaultServerAnswers.SETUP_TASK));
        IRenderedComponent<Home> home = ShowHome();

        home.Find("#subtask-open-41").Click();

        Assert.EndsWith(Home.PathOf(41), navigation.Uri);
    }

    [Fact]
    public async Task A_listed_draft_goes_when_its_task_can_no_longer_be_read()
    {
        UseLanguage("en");
        Server.Answer<IDraftService, IReadOnlyList<DraftSummary>>(service => service.GetMyDraftsAsync(default),
            [new DraftSummary(21, "Set up the rig", DraftKind.Comment, "Half", 0, _clock.GetUtcNow())]);
        IRenderedComponent<Home> home = ShowHome();
        Assert.Equal("Set up the rig", home.Find("#draft-21-comment a bdi").TextContent);
        Server.Answer<IDraftService, IReadOnlyList<DraftSummary>>(service => service.GetMyDraftsAsync(default), []);

        await home.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, 21)));

        Assert.Empty(home.FindAll("#draft-21-comment"));
    }

    [Fact]
    public async Task A_listed_draft_goes_when_access_to_its_project_changes()
    {
        UseLanguage("en");
        Server.Answer<IDraftService, IReadOnlyList<DraftSummary>>(service => service.GetMyDraftsAsync(default),
            [new DraftSummary(21, "Set up the rig", DraftKind.Comment, "Half", 0, _clock.GetUtcNow())]);
        IRenderedComponent<Home> home = ShowHome();
        Server.Answer<IDraftService, IReadOnlyList<DraftSummary>>(service => service.GetMyDraftsAsync(default), []);

        await home.InvokeAsync(() => _changes.RaiseAsync(LiveItem.ProjectList));

        home.WaitForAssertion(() => Assert.Empty(home.FindAll("#draft-21-comment")));
    }

    [Fact]
    public async Task An_editor_closed_before_the_page_is_listened_to_leaves_no_listener()
    {
        UseLanguage("en");
        TaskCompletionSource ready = new();
        _page.Ready = ready.Task;
        IRenderedComponent<CommentComposer> composer = ShowComposer();

        await DisposeComponentsAsync();
        await composer.InvokeAsync(ready.SetResult);

        Assert.Equal(0, _page.Watchers);
    }

    private static (string, DraftKind, long) Saved(SaveDraftForm form) => (form.Text, form.Kind, form.BaseVersion);

    private static bool IsLocked<TComponent>(IRenderedComponent<TComponent> screen, string field) where TComponent : IComponent =>
        screen.Find(field).Closest("fieldset[disabled]") is not null;

    private static DraftView Description(string text) => new(DraftKind.Description, text, 1, false, false, [], []);

    private static DraftView Comment(string text) =>
        new(DraftKind.Comment, text, 1, false, false, [new DraftFileView(7, "sketch.png", 3)], [new DraftLinkView("https://example.com/brief", "Brief")]);

    private static string ValueOf<TComponent>(IRenderedComponent<TComponent> screen, string field) where TComponent : IComponent =>
        screen.Find(field).GetAttribute("value") ?? string.Empty;

    private void Keep(DraftView draft) =>
        Server.Answer<IDraftService, DraftQuery, FoundDraft>(service => service.GetDraftAsync(default!, default), query => new FoundDraft(query.Kind == draft.Kind ? draft : null));

    private IReadOnlyList<DraftQuery> Discards() => Server.Sent<IDraftService, DraftQuery>(service => service.DiscardDraftAsync(default!, default));

    private IRenderedComponent<TaskPane> ShowPane() =>
        Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, DefaultServerAnswers.SETUP_TASK).AddCascadingValue(DefaultServerAnswers.ADMIN));

    private IRenderedComponent<CommentComposer> ShowComposer() =>
        Render<CommentComposer>(parameters => parameters.Add(composer => composer.TaskId, DefaultServerAnswers.SETUP_TASK).Add(composer => composer.ProjectId, 1L).AddCascadingValue(DefaultServerAnswers.ADMIN));

    private IRenderedComponent<Home> ShowHome() => Render<Home>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));
}
