using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>How the form that asks for an approval follows its deliverables, and a review someone else requests while it is open.</summary>
public sealed class RequestApprovalFormTests : LocalisedContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;

    private static TaskDetail Reviewed => DefaultServerAnswers.SETUP_TASK_DETAIL with
    {
        CanEdit = true,
        Review = new WorkReviewView(ReviewOutcome.Approved, false,
        [
            new DeliverableView(5, string.Empty, false, ApprovalRule.All, ReviewOutcome.Approved, false, 1, 1, [new ReviewerView(DefaultServerAnswers.OMAR)], [],
                [new ReviewRoundView(1, DefaultServerAnswers.SARA, DateTimeOffset.UnixEpoch, [])]),
        ]),
    };

    private readonly StubBrowserElements _elements = new();
    private readonly StubChangeFeed _changes = new();

    private IReadOnlyList<RequestApprovalForm> Requested => Server.Sent<IReviewService, RequestApprovalForm>(service => service.RequestApprovalAsync(default!, default));

    public RequestApprovalFormTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IChangeFeed>(_changes);
    }

    [Theory]
    [InlineData("en", "Keep at least one deliverable that is not optional.")]
    [InlineData("ar", "أبقِ مُخرَجًا واحدًا على الأقل غير اختياري.")]
    public void A_request_whose_deliverables_are_all_optional_says_so_beside_the_toggles(string code, string message)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = OpenWithTwo();
        pane.Find("#review-optional-0").Change(true);
        Assert.Empty(pane.FindAll("#review-optional-refusal"));
        pane.Find("#review-optional-1").Change(true);
        pane.Find("#request-approval-form").Submit();

        Assert.Equal(message, pane.Find("#deliverable-fields-1 > #review-optional-refusal").TextContent);
        Assert.Empty(Requested);

        pane.Find("#review-optional-0").Change(false);
        Assert.Empty(pane.FindAll("#review-optional-refusal"));
        pane.Find("#request-approval-form").Submit();
        Assert.Equal([false, true], Assert.Single(Requested).Deliverables.Select(part => part.IsOptional));
    }

    [Fact]
    public void The_deliverable_left_alone_becomes_required_and_takes_the_focus()
    {
        IRenderedComponent<TaskPane> pane = OpenWithTwo();
        pane.Find("#review-optional-1").Change(true);

        pane.Find("#remove-deliverable-0").Click();

        Assert.Equal("deliverable-fields-0", _elements.Focused[^1]);
        Assert.Equal("poster", pane.Find("#review-name-0").GetAttribute("value"));
        Assert.Empty(pane.FindAll("#review-optional-0, .asked-part"));
        pane.Find("#request-approval-form").Submit();
        Assert.False(Assert.Single(Assert.Single(Requested).Deliverables).IsOptional);
    }

    [Fact]
    public void Removing_the_last_deliverable_of_several_moves_focus_to_the_Add_button()
    {
        IRenderedComponent<TaskPane> pane = OpenWithTwo();

        pane.Find("#remove-deliverable-1").Click();

        Assert.Equal("add-deliverable", _elements.Focused[^1]);
    }

    [Theory]
    [InlineData("en", "A review was already requested")]
    [InlineData("ar", "سبق أن طُلبت مراجعة")]
    public async Task An_open_approval_request_keeps_its_words_but_cannot_be_sent_once_a_review_was_requested(string code, string notice)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Open();
        pane.Find("#review-note").Change("Look at the colours");
        Assert.Empty(pane.FindAll("#request-taken"));

        Answer(Reviewed);
        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));

        pane.WaitForAssertion(() => Assert.StartsWith(notice, pane.Find("#request-taken").TextContent, StringComparison.Ordinal));
        Assert.Equal("Look at the colours", pane.Find("#review-note").GetAttribute("value"));
        Assert.True(pane.Find("#request-approval-submit").HasAttribute("disabled"));
        pane.Find("#request-approval-form").Submit();
        Assert.Empty(Requested);

        pane.Find("#review-kind-DecisionRequest").Change(true);
        Assert.Empty(pane.FindAll("#request-taken"));
        Assert.False(pane.Find("#request-approval-submit").HasAttribute("disabled"));
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Request approval", "Ask for a decision")]
    [InlineData("ar", "طلب الموافقة", "طلب قرار")]
    public void The_button_asks_for_a_decision_once_the_task_has_a_review(string code, string approval, string decision)
    {
        UseLanguage(code);
        Assert.Equal(approval, Show().Find("#request-approval-open").TextContent.Trim());
        Answer(Reviewed);

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(decision, pane.Find("#request-approval-open").TextContent.Trim());
        pane.Find("#request-approval-open").Click();
        Assert.Equal(decision, pane.Find("#request-approval").GetAttribute("aria-label"));
        Assert.NotEmpty(pane.FindAll("#decision-question"));
        Assert.Empty(pane.FindAll("#request-taken"));
    }

    [Fact]
    public void The_menu_of_a_task_whose_review_waits_for_the_person_asks_for_a_decision()
    {
        UseLanguage("en");
        Answer(Reviewed with { Status = WorkStatus.InReview, Review = Reviewed.Review! with { Deliverables = [Reviewed.Review.Deliverables[0] with { CanAnswer = true, IsPending = true }] } });
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find($"#{MoreActionsMenu.ButtonIdOf(TaskPane.MENU_ID)}").Click();

        Assert.Equal("Ask for a decision", pane.Find("#request-approval-open").TextContent.Trim());
    }

    private void Answer(TaskDetail detail) => Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), detail);

    private IRenderedComponent<TaskPane> Show() => Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, TASK));

    private IRenderedComponent<TaskPane> Open()
    {
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#request-approval-open").Click();
        return pane;
    }

    /// <summary>The form open on two named deliverables, each with a reviewer.</summary>
    private IRenderedComponent<TaskPane> OpenWithTwo()
    {
        IRenderedComponent<TaskPane> pane = Open();
        pane.Find("#add-deliverable").Click();
        foreach ((int index, string name) in new[] { "video", "poster" }.Index())
        {
            pane.Find($"#review-name-{index}").Change(name);
            pane.Pick($"review-reviewers-{index}", 1);
        }

        return pane;
    }
}
