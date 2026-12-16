using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Comments;
using Hasana.Application.Drafts;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Tasks;
using Hasana.Domain.Drafts;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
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
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));

    private IReadOnlyList<SaveDraftForm> Saves => Server.Sent<IDraftService, SaveDraftForm>(service => service.SaveDraftAsync(default!, default));

    public DraftScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(_changes);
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

    private static (string, DraftKind, long) Saved(SaveDraftForm form) => (form.Text, form.Kind, form.BaseVersion);

    private static DraftView Description(string text) => new(DraftKind.Description, text, 1, false, false, [], []);

    private static DraftView Comment(string text) =>
        new(DraftKind.Comment, text, 1, false, false, [new DraftFileView(7, "sketch.png", 3)], [new DraftLinkView("https://example.com/brief", "Brief")]);

    private static string ValueOf<TComponent>(IRenderedComponent<TComponent> screen, string field) where TComponent : Microsoft.AspNetCore.Components.IComponent =>
        screen.Find(field).GetAttribute("value") ?? string.Empty;

    private void Keep(DraftView draft) =>
        Server.Answer<IDraftService, DraftQuery, FoundDraft>(service => service.GetDraftAsync(default!, default), query => new FoundDraft(query.Kind == draft.Kind ? draft : null));

    private IReadOnlyList<DraftQuery> Discards() => Server.Sent<IDraftService, DraftQuery>(service => service.DiscardDraftAsync(default!, default));

    private IRenderedComponent<TaskPane> ShowPane() =>
        Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, DefaultServerAnswers.SETUP_TASK).AddCascadingValue(DefaultServerAnswers.ADMIN));

    private IRenderedComponent<CommentComposer> ShowComposer() =>
        Render<CommentComposer>(parameters => parameters.Add(composer => composer.TaskId, DefaultServerAnswers.SETUP_TASK).Add(composer => composer.ProjectId, 1L));

    private IRenderedComponent<Home> ShowHome() => Render<Home>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));
}
