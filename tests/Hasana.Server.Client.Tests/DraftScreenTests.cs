using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Refusals;
using Microsoft.AspNetCore.Components;
using Hasana.Application.Comments;
using Hasana.Application.Drafts;
using Hasana.Application.LiveUpdates;
using Hasana.Domain.Drafts;
using Hasana.Domain.Reviews;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What the Task pane, the comment composer and the Home page do with the person's drafts.</summary>
public sealed class DraftScreenTests : LocalisedContextBase
{
    private const string COMMENT = "#comment-body";

    private static readonly TimeSpan PAUSE = TimeSpan.FromSeconds(2);

    private static LiveItem MyDrafts => new(LiveItemKind.Drafts, DefaultServerAnswers.ADMIN.Id);

    private readonly StubChangeFeed _changes = new();
    private readonly StubBrowserDocument _page = new();
    private readonly StubBrowserElements _elements = new();
    private readonly StubBrowserTextArea _textArea = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));

    private IReadOnlyList<SaveDraftForm> Saves => Server.Sent<IDraftService, SaveDraftForm>(service => service.SaveDraftAsync(default!, default));

    public DraftScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(_textArea);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IChangeFeed>(_changes);
        Services.AddSingleton<IBrowserDocument>(_page);
        Services.AddSingleton<TimeProvider>(_clock);
    }

    [Fact]
    public void Typing_saves_one_draft_after_a_pause_and_an_untouched_editor_saves_none()
    {
        UseLanguage("en");
        IRenderedComponent<CommentComposer> composer = ShowComposer();
        _clock.Advance(PAUSE);
        Assert.Empty(Saves);

        composer.Find(COMMENT).Input("One");
        _clock.Advance(TimeSpan.FromSeconds(1));
        composer.Find(COMMENT).Input("One two");
        Assert.Empty(Saves);
        _clock.Advance(PAUSE);

        composer.WaitForAssertion(() => Assert.Equal(("One two", 0L), Saved(Assert.Single(Saves))));
        composer.WaitForAssertion(() => Assert.NotEmpty(composer.FindAll("#comment-draft")));
        _clock.Advance(PAUSE);
        Assert.Single(Saves);
    }

    [Fact]
    public void Someone_who_never_stops_typing_is_still_saved_every_ten_seconds()
    {
        UseLanguage("en");
        IRenderedComponent<CommentComposer> composer = ShowComposer();

        for (int second = 1; second <= 10; second++)
        {
            composer.Find(COMMENT).Input(new string('a', second));
            _clock.Advance(TimeSpan.FromSeconds(1));
        }

        composer.WaitForAssertion(() => Assert.Single(Saves));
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
    public async Task A_change_from_another_tab_reaches_an_untouched_editor_and_not_one_being_typed_in()
    {
        UseLanguage("en");
        IRenderedComponent<CommentComposer> composer = ShowComposer();

        Keep(Comment("From the phone"));
        await composer.InvokeAsync(() => _changes.RaiseAsync(MyDrafts));
        Assert.Equal("From the phone", ValueOf(composer, COMMENT));

        composer.Find(COMMENT).Input("Typing here");
        Keep(Comment("From the phone again") with { Version = 2 });
        await composer.InvokeAsync(() => _changes.RaiseAsync(MyDrafts));
        Assert.Equal("Typing here", ValueOf(composer, COMMENT));
    }

    [Fact]
    public async Task A_draft_thrown_away_elsewhere_leaves_an_untouched_editor()
    {
        UseLanguage("en");
        Keep(Comment("Half a thought"));
        IRenderedComponent<CommentComposer> composer = ShowComposer();

        Server.Answer<IDraftService, FoundDraft>(service => service.GetDraftAsync(default, default), new FoundDraft(null));
        await composer.InvokeAsync(() => _changes.RaiseAsync(MyDrafts));
        _clock.Advance(PAUSE);

        Assert.Equal(string.Empty, ValueOf(composer, COMMENT));
        Assert.Empty(composer.FindAll("#comment-draft"));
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

        Assert.Single(Discards());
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
        TaskCompletionSource<FoundDraft> late = Server.HoldNext<IDraftService, FoundDraft>(service => service.GetDraftAsync(default, default));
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
    [InlineData("en", "Link 2")]
    [InlineData("ar", "رابط 2")]
    public void A_draft_of_a_verdict_names_which_deliverable_it_is_about(string code, string heading)
    {
        UseLanguage(code);
        Server.Answer<IDraftService, IReadOnlyList<DraftSummary>>(service => service.GetMyDraftsAsync(default),
            [new DraftSummary(DraftPlace.OfVerdict(5), "Set up the rig", "Too dark", 0, _clock.GetUtcNow()) { TaskId = 21, Deliverable = new DeliverableHeading(new ExpectedDeliverableName(null, DeliverableCarries.Link), 2, IsTelling: true) }]);

        IRenderedComponent<Home> home = ShowHome();

        Assert.Contains(heading, home.Find("#draft-Verdict-5").TextContent, StringComparison.Ordinal);
        Assert.Contains(heading, home.Find("#discard-Verdict-5").GetAttribute("aria-label")!, StringComparison.Ordinal);
        AssertFitsAPhone(home);
    }

    [Theory]
    [InlineData("en", "Drafts", "Comment", "Attachments: 2", "Discard draft")]
    [InlineData("ar", "المسودات", "تعليق", "المرفقات: 2", "تجاهل المسودة")]
    public void The_home_page_lists_drafts_with_a_link_to_each_task_and_a_way_to_discard_it(string code, string heading, string comment, string files, string discard)
    {
        UseLanguage(code);
        Server.Answer<IDraftService, IReadOnlyList<DraftSummary>>(service => service.GetMyDraftsAsync(default),
        [
            new DraftSummary(DraftPlace.OfComment(21), "Set up the rig", "Half a thought", 0, _clock.GetUtcNow()) { TaskId = 21 },
            new DraftSummary(DraftPlace.OfComment(22), "Paint it", string.Empty, 2, _clock.GetUtcNow()) { TaskId = 22 },
        ]);

        IRenderedComponent<Home> home = ShowHome();

        Assert.Equal(heading, home.Find("#drafts h2").TextContent.Trim());
        IElement first = home.Find("#draft-Comment-21");
        Assert.Equal("/?task=21", first.QuerySelector("a")!.GetAttribute("href"));
        Assert.Contains("Half a thought", first.TextContent);
        Assert.Contains(comment, home.Find("#draft-Comment-22").TextContent);
        Assert.Contains(files, home.Find("#draft-Comment-22").TextContent);
        Assert.Equal(discard, home.Find("#discard-Comment-22").TextContent.Trim());
        Assert.Equal($"{discard}: ⁨{comment} · ⁨Paint it⁩⁩", home.Find("#discard-Comment-22").GetAttribute("aria-label"));
        AssertFitsAPhone(home);

        home.Find("#discard-Comment-22-confirm").Click();

        Assert.Equal([DraftPlace.OfComment(22)], Discards());
    }

    [Fact]
    public void The_home_page_says_when_there_is_no_draft()
    {
        UseLanguage("en");

        IRenderedComponent<Home> home = ShowHome();

        Assert.NotEmpty(home.FindAll("#drafts .empty-line"));
        Assert.Empty(home.FindAll("#draft-list"));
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
        TaskCompletionSource<FoundDraft> slow = Server.Hold<IDraftService, FoundDraft>(service => service.GetDraftAsync(default, default));

        IRenderedComponent<TaskPane> pane = ShowPane();
        Assert.True(IsLocked(pane, COMMENT));
        slow.SetResult(new FoundDraft(null));

        pane.WaitForAssertion(() => Assert.False(IsLocked(pane, COMMENT)));
    }

    [Theory]
    [InlineData("en", "Your saved draft could not be loaded")]
    [InlineData("ar", "تعذّر تحميل مسودتك المحفوظة")]
    public async Task A_draft_that_cannot_be_read_is_not_written_over_and_the_person_is_told(string code, string note)
    {
        UseLanguage(code);
        TaskCompletionSource<FoundDraft> failing = Server.Hold<IDraftService, FoundDraft>(service => service.GetDraftAsync(default, default));
        IRenderedComponent<TaskPane> pane = ShowPane();
        failing.SetException(new HttpRequestException());
        pane.WaitForAssertion(() => Assert.False(IsLocked(pane, COMMENT)));

        pane.Find(COMMENT).Input("Unsure");
        await pane.InvokeAsync(() => { });
        _clock.Advance(PAUSE);

        Assert.Contains(note, pane.Markup);
        Assert.Empty(Saves);
        AssertFitsAPhone(pane);
    }

    [Fact]
    public async Task Without_a_connection_a_comment_takes_no_typing_until_the_draft_can_be_read()
    {
        UseLanguage("en");
        IConnection connection = Services.GetRequiredService<IConnection>();
        connection.Lose();
        Server.Refuse<IDraftService, FoundDraft>(service => service.GetDraftAsync(default, default), Refusal.NoConnection);
        IRenderedComponent<CommentComposer> composer = ShowComposer();
        Assert.True(composer.Find("fieldset.composer-box").HasAttribute("disabled"));
        Assert.DoesNotContain("could not be loaded", composer.Markup);
        Keep(Comment("Old"));

        await composer.InvokeAsync(connection.Answer);

        composer.WaitForAssertion(() => Assert.Equal("Old", composer.Find(COMMENT).GetAttribute("value")));
        Assert.False(composer.Find("fieldset.composer-box").HasAttribute("disabled"));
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
    public async Task Text_typed_after_a_draft_was_removed_elsewhere_is_kept_as_a_new_one_and_the_old_text_stays_removed()
    {
        UseLanguage("en");
        Keep(Comment("Old"));
        IRenderedComponent<CommentComposer> composer = ShowComposer();
        composer.Find(COMMENT).Input("Old and unsaved");
        Server.Answer<IDraftService, FoundDraft>(service => service.GetDraftAsync(default, default), new FoundDraft(null));

        await composer.InvokeAsync(() => _changes.RaiseAsync(MyDrafts));
        _clock.Advance(PAUSE);
        Assert.Empty(Saves);
        composer.Find(COMMENT).Input("Old and unsaved, then new");
        _clock.Advance(PAUSE);

        composer.WaitForAssertion(() => Assert.Equal(("Old and unsaved, then new", 0L), Saved(Assert.Single(Saves))));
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
            Assert.Equal(("Older and newer", 0L), Saved(Saves[^1]));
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
            [new DraftSummary(DraftPlace.OfComment(21), "Set up the rig", "Half", 0, _clock.GetUtcNow()) { TaskId = 21 }]);
        IRenderedComponent<Home> home = ShowHome();
        Assert.Equal("Set up the rig", home.Find("#draft-Comment-21 a bdi").TextContent);
        Server.Answer<IDraftService, IReadOnlyList<DraftSummary>>(service => service.GetMyDraftsAsync(default), []);

        await home.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, 21)));

        Assert.Empty(home.FindAll("#draft-Comment-21"));
    }

    [Fact]
    public async Task A_listed_draft_goes_when_access_to_its_project_changes()
    {
        UseLanguage("en");
        Server.Answer<IDraftService, IReadOnlyList<DraftSummary>>(service => service.GetMyDraftsAsync(default),
            [new DraftSummary(DraftPlace.OfComment(21), "Set up the rig", "Half", 0, _clock.GetUtcNow()) { TaskId = 21 }]);
        IRenderedComponent<Home> home = ShowHome();
        Server.Answer<IDraftService, IReadOnlyList<DraftSummary>>(service => service.GetMyDraftsAsync(default), []);

        await home.InvokeAsync(() => _changes.RaiseAsync(LiveItem.ProjectList));

        home.WaitForAssertion(() => Assert.Empty(home.FindAll("#draft-Comment-21")));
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

    [Theory]
    [InlineData("en", "A comment can have at most 100 files and links.")]
    [InlineData("ar", "لا يزيد التعليق على 100 ملف ورابط.")]
    public void A_comment_with_the_most_files_and_links_takes_no_more_and_one_past_it_is_not_sent(string code, string words)
    {
        UseLanguage(code);
        Keep(WithLinks(98));
        IRenderedComponent<CommentComposer> composer = ShowComposer();
        Assert.Empty(composer.FindAll("#comment-files-full"));

        composer.Find("#comment-attach-link-url").Change("https://example.com/last");
        composer.Find("#comment-attach-link-form").Submit();

        composer.WaitForAssertion(() => Assert.Equal(words, composer.Find("#comment-files-full").TextContent));
        Assert.Empty(composer.FindAll("#comment-attach"));
        AssertFitsAPhone(composer);

        Keep(WithLinks(100));
        IRenderedComponent<CommentComposer> past = ShowComposer();
        past.Find("#comment-form").Submit();
        Assert.Equal(words, past.Find("#comment-files-full.text-error").TextContent);
        Assert.Empty(Server.CallsTo<ICommentService>(service => service.AddCommentAsync(default!, default)));

        past.Find("#comment-files li button").Click();
        past.Find("#comment-form").Submit();
        past.WaitForAssertion(() => Assert.Single(Server.CallsTo<ICommentService>(service => service.AddCommentAsync(default!, default))));

        static DraftView WithLinks(int count) => Comment("Look") with { Links = Enumerable.Range(1, count).Select(number => new DraftLinkView($"https://example.com/{number}", $"Link {number}")).ToList() };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Words_typed_after_sending_are_kept_as_a_new_draft_though_the_person_left_before_the_answer(bool isRefused)
    {
        UseLanguage("en");
        TaskCompletionSource<long> adding = Server.Hold<ICommentService, long>(service => service.AddCommentAsync(default!, default));
        IRenderedComponent<CommentComposer> composer = ShowComposer();
        await composer.Find(COMMENT).InputAsync("First");
        Task sending = composer.Find("#comment-form").SubmitAsync();
        await composer.Find(COMMENT).InputAsync("Second");

        await DisposeComponentsAsync();
        Assert.Empty(Saves);
        if (isRefused)
            adding.SetException(new RefusedException(Refusal.UnknownTask));
        else
            adding.SetResult(41);

        await sending;

        SaveDraftForm saved = Assert.Single(Saves);
        Assert.Equal((DraftPlace.OfComment(DefaultServerAnswers.SETUP_TASK), isRefused ? "First\n\nSecond" : "Second", 0L), (saved.Place, saved.Text, saved.BaseVersion));
    }

    [Fact]
    public async Task A_comment_whose_person_leaves_while_its_html_is_made_is_sent_and_shown_nowhere()
    {
        UseLanguage("en");
        TaskCompletionSource reading = new();
        _textArea.Reading = reading.Task;
        int shown = 0;
        IRenderedComponent<CommentComposer> composer = ShowComposer();
        composer.Render(parameters => parameters.Add(shows => shows.Add, (_, send) =>
        {
            shown++;
            return send();
        }));
        await composer.Find(COMMENT).InputAsync("First");
        Task sending = composer.Find("#comment-form").SubmitAsync();

        await DisposeComponentsAsync();
        reading.SetResult();
        await sending;

        Assert.Equal("First", Assert.Single(Server.Sent<ICommentService, NewCommentForm>(service => service.AddCommentAsync(default!, default))).Body);
        Assert.Equal(0, shown);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_quote_that_waited_for_the_draft_takes_the_focus_only_from_where_it_was_asked_for(bool isFocusMoved)
    {
        UseLanguage("en");
        _elements.IsFocusMoved = isFocusMoved;
        TaskCompletionSource<FoundDraft> restoring = Server.Hold<IDraftService, FoundDraft>(service => service.GetDraftAsync(default, default));
        IRenderedComponent<CommentComposer> composer = ShowComposer();
        await composer.InvokeAsync(() => composer.Instance.QuoteAsync(DefaultServerAnswers.COMMENTS[0]));

        restoring.SetResult(new FoundDraft(Comment("Kept")));

        composer.WaitForAssertion(() => Assert.StartsWith("Kept\n\n> Looks good", ValueOf(composer, COMMENT), StringComparison.Ordinal));
        Assert.Equal(isFocusMoved ? [] : [CommentComposer.FIELD_ID], _elements.Focused);
    }

    private static (string, long) Saved(SaveDraftForm form) => (form.Text, form.BaseVersion);

    private static bool IsLocked<TComponent>(IRenderedComponent<TComponent> screen, string field) where TComponent : IComponent =>
        screen.Find(field).Closest("fieldset[disabled]") is not null;

    private static DraftView Comment(string text) =>
        new(text, 1, false, [new DraftFileView(7, "sketch.png", 3)], [new DraftLinkView("https://example.com/brief", "Brief")]);

    private static string ValueOf<TComponent>(IRenderedComponent<TComponent> screen, string field) where TComponent : IComponent =>
        screen.Find(field).GetAttribute("value") ?? string.Empty;

    private void Keep(DraftView draft) =>
        Server.Answer<IDraftService, FoundDraft>(service => service.GetDraftAsync(default, default), new FoundDraft(draft));

    private IReadOnlyList<DraftPlace> Discards() => Server.Sent<IDraftService, DraftPlace>(service => service.DiscardDraftAsync(default, default));

    private IRenderedComponent<TaskPane> ShowPane() =>
        Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, DefaultServerAnswers.SETUP_TASK).AddCascadingValue(DefaultServerAnswers.ADMIN));

    private IRenderedComponent<CommentComposer> ShowComposer() =>
        Render<CommentComposer>(parameters => parameters.Add(composer => composer.TaskId, DefaultServerAnswers.SETUP_TASK).Add(composer => composer.ProjectId, 1L)
            .Add(composer => composer.Add, (_, send) => send()).AddCascadingValue(DefaultServerAnswers.ADMIN));

    private IRenderedComponent<Home> ShowHome() => Render<Home>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));
}
