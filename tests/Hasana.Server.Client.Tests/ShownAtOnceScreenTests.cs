using Bunit;
using Hasana.Application.Decisions;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>That a request, a verdict and a recorded decision show before the server answers, and come back with the words typed when it refuses them.</summary>
public sealed class ShownAtOnceScreenTests : LocalisedContextBase
{
    private const long TASK = 21;
    private const long DELIVERABLE = 5;

    private static readonly SignedInPerson SARA = DefaultServerAnswers.ADMIN with { Id = DefaultServerAnswers.SARA.Id, Name = DefaultServerAnswers.SARA.Name };

    public ShownAtOnceScreenTests()
    {
        UseLanguage("en");
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.OMAR, DefaultServerAnswers.SAAD], [], [], [], []) { SuggestedId = DefaultServerAnswers.OMAR.Id });
    }

    [Fact]
    public void The_person_suggested_is_asked_in_two_presses_and_waited_on_at_once()
    {
        TaskCompletionSource<object?> answer = Server.Hold<IReviewService>(service => service.RequestApprovalAsync(default!, default));
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#request-approval-open").Click();
        Assert.Equal(DefaultServerAnswers.OMAR.Name, pane.PickedIn("review-reviewers-0"));
        pane.Find("#request-approval-submit").Closest("form")!.Submit();

        Assert.Contains(DefaultServerAnswers.OMAR.Name, pane.Find("#task-review").TextContent, StringComparison.Ordinal);
        Assert.Contains("In review", pane.Find("#task-status-line").TextContent, StringComparison.Ordinal);
        Assert.True(pane.Find("#request-approval").HasAttribute("hidden"));
        Assert.Equal([DefaultServerAnswers.OMAR.Id], Assert.Single(Assert.Single(Server.Sent<IReviewService, RequestApprovalForm>(service => service.RequestApprovalAsync(default!, default))).Deliverables).ReviewerIds);
        answer.SetResult(null);
        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("#request-approval")));
    }

    [Fact]
    public void A_refused_request_is_taken_back_and_its_form_stands_as_it_was_filled_in()
    {
        TaskCompletionSource<object?> answer = Server.Hold<IReviewService>(service => service.RequestApprovalAsync(default!, default));
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#request-approval-open").Click();
        pane.Pick("review-reviewers-0", 1);
        pane.Find("#review-note").Change("Look at the poster");
        pane.Find("#request-approval-form").Submit();
        Assert.NotEmpty(pane.FindAll("#task-review"));

        answer.SetException(new RefusedException(Refusal.ReviewReviewerNotAllowed));

        pane.WaitForAssertion(() => Assert.False(pane.Find("#request-approval").HasAttribute("hidden")));
        Assert.Empty(pane.FindAll("#task-review"));
        Assert.NotEmpty(pane.FindAll("#request-approval [role=alert]"));
        Assert.Equal((DefaultServerAnswers.SAAD.Name, "Look at the poster"), (pane.PickedIn("review-reviewers-0"), pane.Find("#review-note").GetAttribute("value")));
    }

    [Fact]
    public void A_person_asked_reads_who_asks_and_approves_in_one_press()
    {
        TaskCompletionSource<object?> answer = Server.Hold<IReviewService>(service => service.GiveVerdictAsync(default!, default));
        AskSara();
        IRenderedComponent<TaskPane> pane = Show();
        Assert.StartsWith($"{DefaultServerAnswers.OMAR.Name} asks you to approve this", pane.Find($"#deliverable-asked-{DELIVERABLE}").TextContent.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty), StringComparison.Ordinal);

        pane.Find($"#verdict-{DELIVERABLE}-Approve").Closest("form")!.Submit();

        Assert.Empty(pane.FindAll($"#deliverable-asked-{DELIVERABLE}"));
        Assert.Equal("Approved", pane.Find($"#reviewer-{DELIVERABLE}-{SARA.Id} .status-badge").TextContent.Trim());
        answer.SetResult(null);
    }

    [Fact]
    public void A_refused_verdict_is_taken_back_with_its_reason_still_written()
    {
        TaskCompletionSource<object?> answer = Server.Hold<IReviewService>(service => service.GiveVerdictAsync(default!, default));
        AskSara();
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find($"#verdict-{DELIVERABLE}-RequestChanges").Click();
        pane.Find($"#verdict-comment-{DELIVERABLE}").Input("Darker");
        pane.Find($"#verdict-{DELIVERABLE}-RequestChanges").Click();
        Assert.Contains("Darker", pane.Find($"#reviewer-{DELIVERABLE}-{SARA.Id}").TextContent, StringComparison.Ordinal);

        answer.SetException(new RefusedException(Refusal.ReviewReviewerNotAllowed));

        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll($"#deliverable-asked-{DELIVERABLE}")));
        Assert.Equal("Darker", pane.Find($"#verdict-comment-{DELIVERABLE}").GetAttribute("value"));
    }

    [Fact]
    public void A_review_its_only_reviewer_declines_says_at_once_that_nobody_is_asked()
    {
        TaskCompletionSource<object?> answer = Server.Hold<IReviewService>(service => service.DeclineAsync(default!, default));
        AskSara();
        IRenderedComponent<TaskPane> pane = Show();
        Assert.Empty(pane.FindAll($"#deliverable-unasked-{DELIVERABLE}"));

        pane.Find($"#decline-review-{DELIVERABLE}-open").Click();
        pane.Find($"#decline-review-comment-{DELIVERABLE}").Change("On leave");
        pane.Find($"#decline-review-{DELIVERABLE} form").Submit();

        Assert.Contains("Nobody is asked", pane.Find($"#deliverable-unasked-{DELIVERABLE}").TextContent, StringComparison.Ordinal);
        answer.SetResult(null);
    }

    [Fact]
    public void A_recorded_decision_is_listed_at_once_and_taken_back_with_its_words_kept_when_refused()
    {
        Server.Answer<IRecordedDecisionService, IReadOnlyList<RecordedDecisionSummary>>(service => service.GetForTaskAsync(0, default), []);
        TaskCompletionSource<object?> answer = Server.Hold<IRecordedDecisionService>(service => service.RecordAsync(default!, default));
        Answer(DefaultServerAnswers.SETUP_TASK_DETAIL with { Homes = [new TaskHomeView(DefaultServerAnswers.LAUNCH, "Launch", null, null, true)] });
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#task-record-decision-open").Click();
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.Find("#task-record-decision-fields-date").TextContent.Trim()));
        pane.Find("#task-record-decision-fields-what").Change("Ship in June");
        pane.Find("#task-record-decision-form").Submit();
        Assert.Contains("Ship in June", pane.Find("#task-recorded-decisions").TextContent, StringComparison.Ordinal);

        answer.SetException(new RefusedException(Refusal.UnknownProject));

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("#task-recorded-decisions")));
        Assert.Equal("Ship in June", pane.Find("#task-record-decision-fields-what").GetAttribute("value"));
        Assert.NotEmpty(pane.FindAll("#task-record-decision [role=alert]"));
    }

    /// <summary>Has Omar ask Sara, who reads the task, to approve it.</summary>
    private void AskSara() => Answer(DefaultServerAnswers.SETUP_TASK_DETAIL with
    {
        Status = WorkStatus.InReview,
        Review = new WorkReviewView(ReviewOutcome.Pending, false,
        [
            new DeliverableView(DELIVERABLE, string.Empty, false, ApprovalRule.All, ReviewOutcome.Pending, false, 0, 1, [new ReviewerView(DefaultServerAnswers.SARA)], [DefaultServerAnswers.SARA],
                [new ReviewRoundView(1, DefaultServerAnswers.OMAR, DefaultServerAnswers.POSTED, [])], CanAnswer: true, CanDecline: true, IsPending: true),
        ]),
    });

    private void Answer(TaskDetail task) => Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), task);

    private IRenderedComponent<TaskPane> Show() => Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, TASK).AddCascadingValue(SARA));
}
