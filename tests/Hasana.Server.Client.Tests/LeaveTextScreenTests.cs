using Bunit;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What asks before leaving a Decision request, its answer, a Recorded decision or a changed comment that is not sent.</summary>
public sealed class LeaveTextScreenTests : LocalisedContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;
    private const string ELSEWHERE = "/projects";

    private readonly StubBrowserElements _elements = new();

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public LeaveTextScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Server.Answer<IDecisionRequestService>(service => service.AskAsync(default!, default));
        Server.Answer<IDecisionRequestService>(service => service.DecideAsync(default!, default));
    }

    [Theory]
    [InlineData("en", "Leave without saving?", "Keep editing")]
    [InlineData("ar", "المغادرة دون حفظ؟", "متابعة التعديل")]
    public void Closing_an_unsent_Decision_request_asks_first_and_staying_opens_it_as_it_was(string code, string asks, string stay)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#request-approval-open").Click();
        pane.Find("#review-kind-DecisionRequest").Change(true);
        pane.Find("#decision-context").Input("Two quotes came in.");

        pane.Find("#request-approval-cancel").Click();

        Assert.Equal(["request-approval-leave-dialog"], _elements.OpenedDialogs);
        Assert.Equal(asks, pane.Find("#request-approval-leave-dialog-title").TextContent);
        Assert.Equal(stay, pane.Find("#request-approval-leave-stay").TextContent.Trim());
        pane.Find("#request-approval-leave-stay").Click();
        Assert.Equal(["request-approval-leave-dialog"], _elements.OpenedDialogs);
        Assert.Equal("Two quotes came in.", pane.Find("#decision-context").GetAttribute("value"));
        pane.Find("#request-approval-cancel").Click();
        pane.Find("#request-approval-leave").Click();
        pane.Find("#request-approval-open").Click();
        pane.Find("#review-kind-DecisionRequest").Change(true);
        Assert.Empty(pane.Find("#decision-context").GetAttribute("value") ?? string.Empty);
    }

    [Theory]
    [InlineData("note")]
    [InlineData("reviewer")]
    [InlineData("date")]
    public async Task Closing_an_approval_request_that_was_changed_asks_first_and_one_left_as_filled_in_does_not(string changed)
    {
        UseLanguage("en");
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.OMAR, DefaultServerAnswers.SARA], [], [], [], []) { SuggestedId = DefaultServerAnswers.SARA.Id });
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#request-approval-open").Click();
        Assert.Equal(DefaultServerAnswers.SARA.Name, pane.PickedIn("review-reviewers-0"));
        pane.Find("#request-approval").KeyDown("Escape");
        Assert.Empty(_elements.OpenedDialogs);
        Assert.Empty(pane.FindAll("#request-approval"));

        pane.Find("#request-approval-open").Click();
        await ChangeAsync(pane, changed);
        pane.Find("#request-approval").KeyDown("Escape");

        Assert.Equal(["request-approval-leave-dialog"], _elements.OpenedDialogs);
        pane.Find("#request-approval-leave").Click();
        pane.Find("#request-approval-open").Click();
        Assert.Empty(pane.Find("#review-note").GetAttribute("value") ?? string.Empty);
    }

    [Fact]
    public void An_untouched_or_sent_Decision_request_closes_without_asking()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#request-approval-open").Click();
        pane.Find("#review-kind-DecisionRequest").Change(true);
        pane.Find("#request-approval-cancel").Click();
        Assert.Empty(_elements.OpenedDialogs);

        pane.Find("#request-approval-open").Click();
        pane.Find("#review-kind-DecisionRequest").Change(true);
        pane.Find("#decision-question").Change("Which vendor?");
        pane.Pick("decision-decider", 0);
        pane.Find("#request-approval-form").Submit();
        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("#request-approval-form")));

        Navigation.NavigateTo(ELSEWHERE);
        Assert.Empty(_elements.OpenedDialogs);
        Assert.EndsWith(ELSEWHERE, Navigation.Uri);
    }

    [Fact]
    public void Leaving_the_page_with_an_unsent_answer_asks_first()
    {
        UseLanguage("en");
        Ask(Asked(8));
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#decide-answer-8").Input("Vendor A");
        string here = Navigation.Uri;

        Navigation.NavigateTo(ELSEWHERE);

        Assert.Equal(["decide-leave-8-dialog"], _elements.OpenedDialogs);
        Assert.Equal(here, Navigation.Uri);
        pane.Find("#decide-leave-8").Click();
        Assert.EndsWith(ELSEWHERE, Navigation.Uri);
    }

    [Fact]
    public void Agreeing_to_lose_each_of_two_unsent_answers_leaves_the_page()
    {
        UseLanguage("en");
        Ask(Asked(8), Asked(9));
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#decide-answer-8").Input("Vendor A");
        pane.Find("#decide-answer-9").Input("In May");
        Navigation.NavigateTo(ELSEWHERE);

        pane.Find("#decide-leave-8").Click();
        pane.Find("#decide-leave-9").Click();

        Assert.EndsWith(ELSEWHERE, Navigation.Uri);
    }

    [Theory]
    [InlineData("en", "Leave without saving?")]
    [InlineData("ar", "المغادرة دون حفظ؟")]
    public void Closing_the_task_with_unsent_answers_asks_once_for_all_and_staying_keeps_them(string code, string asks)
    {
        UseLanguage(code);
        Ask(Asked(8), Asked(9));
        int closings = 0;
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, TASK).Add(shown => shown.OnClose, () => closings++));
        pane.Find("#decide-answer-8").Input("Vendor A");
        pane.Find("#decide-answer-9").Input("In May");

        pane.Find($"#{TaskPane.CLOSE_ID}").Click();

        Assert.Equal(["decide-leave-8-dialog"], _elements.OpenedDialogs);
        Assert.Equal(asks, pane.Find("#decide-leave-8-dialog-title").TextContent);
        pane.Find("#decide-leave-8-stay").Click();
        Assert.Equal(0, closings);
        Assert.Equal("Vendor A", pane.Find("#decide-answer-8").GetAttribute("value"));

        pane.Find($"#{TaskPane.CLOSE_ID}").Click();
        pane.Find("#decide-leave-8").Click();

        Assert.Equal(1, closings);
        Assert.Equal(["decide-leave-8-dialog", "decide-leave-8-dialog"], _elements.OpenedDialogs);
    }

    [Fact]
    public void Agreeing_to_lose_unsent_answers_goes_where_closing_the_task_leads_without_asking_again()
    {
        UseLanguage("en");
        Ask(Asked(8), Asked(9));
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, TASK).Add(shown => shown.OnClose, () => Navigation.NavigateTo(ELSEWHERE)));
        pane.Find("#decide-answer-8").Input("Vendor A");
        pane.Find("#decide-answer-9").Input("In May");

        pane.Find($"#{TaskPane.CLOSE_ID}").Click();
        pane.Find("#decide-leave-8").Click();

        Assert.EndsWith(ELSEWHERE, Navigation.Uri);
        Assert.Equal(["decide-leave-8-dialog"], _elements.OpenedDialogs);
    }

    [Fact]
    public void A_sent_answer_leaves_nothing_to_ask_about()
    {
        UseLanguage("en");
        Ask(Asked(8));
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#decide-answer-8").Input("Vendor A");
        pane.Find("#decide-form-8").Submit();

        Navigation.NavigateTo(ELSEWHERE);

        Assert.Empty(_elements.OpenedDialogs);
        Assert.Equal("Vendor A", Assert.Single(Server.Sent<IDecisionRequestService, DecideForm>(service => service.DecideAsync(default!, default))).Answer);
    }

    [Theory]
    [InlineData("en", "Leave without saving?")]
    [InlineData("ar", "المغادرة دون حفظ؟")]
    public void Closing_an_unsaved_Recorded_decision_asks_first(string code, string asks)
    {
        UseLanguage(code);
        IRenderedComponent<RecordDecision> form = Render<RecordDecision>(parameters => parameters.Add(shown => shown.Id, "record").Add(shown => shown.Projects, [new ProjectChoice(1, "Launch")])
            .Add(shown => shown.Record, (_, send) => send()));
        form.Find("#record-open").Click();
        form.Find("#record-cancel").Click();
        Assert.Empty(_elements.OpenedDialogs);
        form.Find("#record-open").Click();
        form.Find("#record-fields-why").Input("It is cheaper");

        form.Find("#record-cancel").Click();

        Assert.Equal(["record-leave-dialog"], _elements.OpenedDialogs);
        Assert.Equal(asks, form.Find("#record-leave-dialog-title").TextContent);
        form.Find("#record-leave").Click();
        Assert.Empty(form.FindAll("#record-form"));
        form.Find("#record-open").Click();
        Assert.Empty(form.Find("#record-fields-why").GetAttribute("value") ?? string.Empty);
    }

    [Fact]
    public async Task Cancelling_a_changed_Recorded_decision_asks_first_and_an_unchanged_one_does_not()
    {
        UseLanguage("en");
        Server.Answer<IRecordedDecisionService, RecordedDecisionView>(service => service.GetAsync(0, default),
            new RecordedDecisionView(new RecordedDecisionSummary(5, 1, "Ship in May", new DateOnly(2026, 12, 7), []), "Launch", true, "Budget", "<p>Budget</p>", [], [], new RecordedDecisionHistory([], HasMore: false), [], 2));
        IRenderedComponent<RecordedDecisionDetails> details = Render<RecordedDecisionDetails>(parameters => parameters.Add(shown => shown.Id, "details").Add(shown => shown.DecisionId, 5));
        await details.WaitForElement("#details-edit-open").ClickAsync();
        await details.WaitForElement("#details-cancel").ClickAsync();
        Assert.Empty(_elements.OpenedDialogs);
        details.Find("#details-edit-open").Click();
        await details.WaitForElement("#details-edit-fields-why").InputAsync("Budget and time");

        details.Find("#details-cancel").Click();

        Assert.Equal(["details-leave-dialog"], _elements.OpenedDialogs);
        Assert.NotEmpty(details.FindAll("#details-edit-fields-why"));
        details.Find("#details-leave").Click();
        Assert.Empty(details.FindAll("#details-edit-fields-why"));
    }

    [Fact]
    public async Task Closing_the_task_with_a_changed_comment_asks_first_and_an_unchanged_one_does_not()
    {
        UseLanguage("en");
        AnswerOwnComment();
        int closings = 0;
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, TASK).Add(shown => shown.OnClose, () => closings++));
        await pane.WaitForElement("#edit-comment-2").ClickAsync();
        pane.Find($"#{TaskPane.CLOSE_ID}").Click();
        Assert.Empty(_elements.OpenedDialogs);
        Assert.Equal(1, closings);

        pane.Find("#comment-edit-2").Input("Better");
        pane.Find($"#{TaskPane.CLOSE_ID}").Click();

        Assert.Equal(["comment-edit-2-leave-dialog"], _elements.OpenedDialogs);
        pane.Find("#comment-edit-2-leave-stay").Click();
        Assert.Equal((1, "Better"), (closings, pane.Find("#comment-edit-2").GetAttribute("value")));
        pane.Find($"#{TaskPane.CLOSE_ID}").Click();
        pane.Find("#comment-edit-2-leave").Click();
        Assert.Equal(2, closings);
    }

    [Theory]
    [InlineData("en", "Leave without saving?")]
    [InlineData("ar", "المغادرة دون حفظ؟")]
    public void Leaving_the_page_with_a_changed_comment_on_a_Status_update_asks_first(string code, string asks)
    {
        UseLanguage(code);
        IRenderedComponent<StatusUpdateComments> comments = Render<StatusUpdateComments>(parameters => parameters.Add(shown => shown.StatusUpdateId, 4).Add(shown => shown.UpdateName, "Week two")
            .Add(shown => shown.ProjectId, 5).Add(shown => shown.Comments, [DefaultServerAnswers.COMMENTS[1] with { Markdown = "Mine" }]));
        string here = Navigation.Uri;
        comments.Find("#edit-status-update-comment-2").Click();
        comments.Find("#status-update-comment-edit-2").Input("Better");

        Navigation.NavigateTo(ELSEWHERE);

        Assert.Equal(["status-update-comment-edit-2-leave-dialog"], _elements.OpenedDialogs);
        Assert.Equal(asks, comments.Find("#status-update-comment-edit-2-leave-dialog-title").TextContent);
        Assert.Equal(here, Navigation.Uri);
        comments.Find("#status-update-comment-edit-2-leave").Click();
        Assert.EndsWith(ELSEWHERE, Navigation.Uri);
    }

    private void AnswerOwnComment() =>
        Server.Answer<ICommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default), [DefaultServerAnswers.COMMENTS[1] with { Markdown = "Mine" }]);

    private static async Task ChangeAsync(IRenderedComponent<TaskPane> pane, string changed)
    {
        IRenderedComponent<DatePicker> due = pane.FindComponents<DatePicker>().Single(picker => picker.Instance.Id == "review-due-0");
        if (changed == "note")
            pane.Find("#review-note").Change("Look at the colours");
        else if (changed == "reviewer")
            pane.Pick("review-reviewers-0-add", 0);
        else
            await due.InvokeAsync(() => due.Instance.ValueChanged.InvokeAsync(new DateOnly(2030, 1, 7)));
    }

    private static DecisionRequestView Asked(long id) => new(id, 3, true, true, true, false,
        [new DecisionRoundView(1, DefaultServerAnswers.OMAR, DefaultServerAnswers.SARA, "Which vendor?", string.Empty, new(new DateOnly(2026, 12, 3), 2), [], DefaultServerAnswers.POSTED)], true);

    private void Ask(params DecisionRequestView[] decisions) =>
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { DecisionRequests = decisions });

    private IRenderedComponent<TaskPane> Show() => Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, TASK));
}
