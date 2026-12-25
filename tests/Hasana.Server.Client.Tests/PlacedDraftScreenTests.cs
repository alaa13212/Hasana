using Bunit;
using Hasana.Application.Drafts;
using Hasana.Application.Goals;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Drafts;
using Hasana.Domain.Goals;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What the composers of Status updates, their comments and Verdicts do with the person's drafts.</summary>
public sealed class PlacedDraftScreenTests : LocalisedContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;
    private const long DELIVERABLE = 5;
    private const long UPDATE = 31;

    private static readonly TimeSpan PAUSE = TimeSpan.FromSeconds(2);

    private readonly StubChangeFeed _changes = new();
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);

    private IReadOnlyList<SaveDraftForm> Saves => Server.Sent<IDraftService, SaveDraftForm>(service => service.SaveDraftAsync(default!, default));

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public PlacedDraftScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDocument>(new StubBrowserDocument());
        Services.AddSingleton<IChangeFeed>(_changes);
        Services.AddSingleton<TimeProvider>(_clock);
        Server.Answer<IStatusUpdateService, StatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default), new StatusUpdateList(true, null, []));
        Server.Answer<IStatusUpdateService, ProgressSnapshot>(service => service.GetProgressAsync(0, default), new ProgressSnapshot(9, 6, 0, 0, 1));
        Server.Answer<IStatusUpdateService, long>(service => service.PostAsync(default!, default), 32);
        Server.Answer<IStatusUpdateCommentService, long>(service => service.AddCommentAsync(default!, default), 41);
        Server.Answer<IReviewService>(service => service.GiveVerdictAsync(default!, default));
    }

    [Theory]
    [InlineData("en", "Discard draft")]
    [InlineData("ar", "تجاهل المسودة")]
    public void A_half_written_Status_update_comes_back_whole(string code, string discard)
    {
        UseLanguage(code);
        Keep(Draft("Rig **done**") with { Update = Update(StatusUpdateValue.AtRisk, null) });

        IRenderedComponent<StatusUpdateComposerPage> page = Compose();

        Assert.True(page.Find("#status-update-value-AtRisk").HasAttribute("checked"));
        Assert.Equal("Week three", page.Find("#status-update-title").GetAttribute("value"));
        Assert.Equal("Rig **done**", page.Find("#status-update-current").GetAttribute("value"));
        Assert.Equal("Shots", page.Find("#status-update-next").GetAttribute("value"));
        Assert.Equal(discard, page.Find("#status-update-draft-discard").TextContent.Trim());
        AssertFitsAPhone(page);
    }

    [Fact]
    public void The_line_about_a_draft_has_its_place_beside_the_form_before_there_is_a_draft()
    {
        UseLanguage("en");

        IRenderedComponent<StatusUpdateComposerPage> page = Compose();

        Assert.Empty(page.Find("#status-update-form + .draft-place").Children);
    }

    [Fact]
    public void Every_part_of_a_Status_update_is_kept_as_it_is_typed_and_posting_keeps_no_more()
    {
        UseLanguage("en");
        IRenderedComponent<StatusUpdateComposerPage> page = Compose();
        page.Find("#status-update-value-OffTrack").Change(true);
        page.Find("#status-update-title").Change("Week four");
        page.Find("#status-update-next").Input("Sound");
        _clock.Advance(PAUSE);

        page.WaitForAssertion(() => Assert.Single(Saves));
        Assert.Equal(DraftPlace.OfStatusUpdate(DefaultServerAnswers.LAUNCH), Saves[0].Place);
        Assert.Equal((StatusUpdateValue.OffTrack, "Week four", "Sound"), (Saves[0].Update!.Value, Saves[0].Update!.Title, Saves[0].Update!.NextSteps));
        page.Find("#status-update-form").Submit();
        page.WaitForAssertion(() => Assert.EndsWith(ProjectLink.OverviewPathOf(DefaultServerAnswers.LAUNCH), Navigation.Uri));
        _clock.Advance(PAUSE);
        Assert.Single(Saves);
    }

    [Fact]
    public void A_status_picked_before_opening_the_composer_stands_over_the_draft_and_leaves_the_address()
    {
        UseLanguage("en");
        Keep(Draft("Rig done") with { Update = Update(StatusUpdateValue.OnTrack, null) });
        Navigation.NavigateTo($"/projects/{DefaultServerAnswers.LAUNCH}/status-updates/new?{ProjectLink.VALUE_QUERY}=OffTrack");

        IRenderedComponent<StatusUpdateComposerPage> page = Compose();

        page.WaitForAssertion(() => Assert.EndsWith("/status-updates/new", Navigation.Uri));
        Assert.True(page.Find("#status-update-value-OffTrack").HasAttribute("checked"));
        Assert.Equal("Rig done", page.Find("#status-update-current").GetAttribute("value"));
    }

    [Fact]
    public void A_half_written_Status_update_of_a_goal_comes_back()
    {
        UseLanguage("en");
        Server.Answer<IGoalStatusUpdateService, GoalStatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default), new GoalStatusUpdateList(true, null, []));
        Keep(Draft("Half the hours") with { Update = Update(null, GoalStatus.AtRisk) });

        IRenderedComponent<GoalStatusUpdateComposerPage> page = Render<GoalStatusUpdateComposerPage>(parameters => parameters.Add(composer => composer.GoalId, 4));

        page.WaitForAssertion(() => Assert.True(page.Find("#status-update-value-AtRisk").HasAttribute("checked")));
        Assert.Equal("Half the hours", page.Find("#status-update-current").GetAttribute("value"));
    }

    [Fact]
    public void A_comment_on_a_Status_update_is_kept_and_what_is_typed_while_it_is_sent_stays()
    {
        UseLanguage("en");
        Keep(Draft("Looks "));
        IRenderedComponent<StatusUpdateComments> comments = Render<StatusUpdateComments>(parameters => parameters.Add(shown => shown.StatusUpdateId, UPDATE).Add(shown => shown.ProjectId, DefaultServerAnswers.LAUNCH));
        string body = $"#status-update-comment-body-{UPDATE}";
        Assert.Equal("Looks ", comments.Find(body).GetAttribute("value"));
        comments.Find(body).Input("Looks good");
        _clock.Advance(PAUSE);
        comments.WaitForAssertion(() => Assert.Equal((DraftPlace.OfStatusUpdateComment(UPDATE), "Looks good"), (Assert.Single(Saves).Place, Saves[0].Text)));

        TaskCompletionSource<long> sending = Server.HoldNext<IStatusUpdateCommentService, long>(service => service.AddCommentAsync(default!, default));
        comments.Find($"#status-update-comment-form-{UPDATE}").Submit();
        comments.Find(body).Input("Looks good And more");
        sending.SetResult(41);

        comments.WaitForAssertion(() => Assert.Equal("And more", comments.Find(body).GetAttribute("value")));
    }

    [Theory]
    [InlineData("en", "Discard draft")]
    [InlineData("ar", "تجاهل المسودة")]
    public void The_words_of_a_Verdict_come_back_and_go_once_it_is_given(string code, string discard)
    {
        UseLanguage(code);
        Review();
        Keep(Draft("**Darker**"));
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, TASK));

        pane.WaitForAssertion(() => Assert.Equal("**Darker**", pane.Find("#verdict-comment-5").GetAttribute("value")));
        Assert.Equal(discard, pane.Find("#verdict-draft-5-discard").TextContent.Trim());
        Assert.Contains(Server.Sent<IDraftService, DraftPlace>(service => service.GetDraftAsync(default, default)), place => place == DraftPlace.OfVerdict(DELIVERABLE));
        AssertFitsAPhone(pane);
        pane.Find("#verdict-5-RequestChanges").Click();

        Assert.Equal("**Darker**", Assert.Single(Server.Sent<IReviewService, VerdictForm>(service => service.GiveVerdictAsync(default!, default))).Comment);
        pane.WaitForAssertion(() => Assert.Empty(pane.Find("#verdict-comment-5").GetAttribute("value") ?? string.Empty));
        Assert.Empty(pane.FindAll("#verdict-draft-5"));
    }

    [Fact]
    public async Task Words_of_a_Verdict_typed_on_another_device_show_here()
    {
        UseLanguage("en");
        Review();
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, TASK).AddCascadingValue(DefaultServerAnswers.ADMIN));

        Keep(Draft("Darker"));
        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Drafts, DefaultServerAnswers.ADMIN.Id)));

        pane.WaitForAssertion(() => Assert.Equal("Darker", pane.Find("#verdict-comment-5").GetAttribute("value")));
    }

    private static DraftView Draft(string text) => new(text, 3, false, [], []);

    private static DraftUpdateView Update(StatusUpdateValue? value, GoalStatus? goalStatus) =>
        DraftUpdateView.From(new DraftUpdateForm { Value = value, GoalStatus = goalStatus, Title = "Week three", NextSteps = "Shots" });

    private void Keep(DraftView draft) => Server.Answer<IDraftService, FoundDraft>(service => service.GetDraftAsync(default, default), new FoundDraft(draft));

    private void Review()
    {
        DeliverableView deliverable = new(DELIVERABLE, string.Empty, false, ApprovalRule.All, ReviewOutcome.Pending, false, 0, 1, [new ReviewerView(DefaultServerAnswers.SARA)], [DefaultServerAnswers.SARA],
            [new ReviewRoundView(1, DefaultServerAnswers.OMAR, DefaultServerAnswers.POSTED, [])]);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Status = WorkStatus.InReview, Review = new WorkReviewView(ReviewOutcome.Pending, false, [deliverable with { CanAnswer = true }]) });
    }

    private IRenderedComponent<StatusUpdateComposerPage> Compose() =>
        WaitUntilEditable(Render<StatusUpdateComposerPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH)));
}
