using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Intake;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Reviews;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class TaskDecisionTests : LocalisedContextBase
{
    private const long TASK = 21;
    private const long DECISION = 7;
    private const string QUESTION = "Which vendor do we book?";

    private static readonly DateTimeOffset ASKED = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly StubTaskService _tasks = new();
    private readonly StubReviewService _reviews = new();
    private readonly StubDecisionRequestService _decisions = new();
    private readonly StubTaskActivityService _history = new();

    public TaskDecisionTests()
    {
        Services.AddSingleton<ITaskService>(_tasks);
        Services.AddSingleton<IReviewService>(_reviews);
        Services.AddSingleton<IDecisionRequestService>(_decisions);
        Services.AddSingleton<IProjectService>(new StubProjectService());
        Services.AddSingleton<ITaskHomeService>(new StubTaskHomeService());
        Services.AddSingleton<ICustomFieldService>(new StubCustomFieldService());
        Services.AddSingleton<ITagService>(new StubTagService());
        Services.AddSingleton<IFollowerService>(new StubFollowerService());
        Services.AddSingleton<IIntakeService>(new StubIntakeService());
        Services.AddSingleton<ICommentService>(new StubCommentService());
        Services.AddSingleton<ITaskActivityService>(_history);
        Services.AddSingleton<ITeamService>(new StubTeamService());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
    }

    [Theory]
    [InlineData("en", "Work review", "Decision request", "Question", "Context", "Decider", "Answer by", "Required: the task cannot be completed while this is open", "Add option")]
    [InlineData("ar", "مراجعة العمل", "طلب قرار", "السؤال", "السياق", "صاحب القرار", "الرد بحلول", "مطلوب: لا يمكن إكمال المهمة ما دام هذا الطلب مفتوحًا", "إضافة خيار")]
    public void Request_approval_offers_a_Work_review_and_a_Decision_request(
        string code, string work, string decision, string question, string context, string decider, string answerBy, string required, string addOption)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal([work, decision], pane.FindAll("#review-kind input").Select(choice => choice.GetAttribute("aria-label")));
        pane.Find("#review-kind-DecisionRequest").Change(true);

        Assert.Empty(pane.FindAll("#review-reviewers-0"));
        Assert.Equal(question, pane.Find("label[for=decision-question]").TextContent);
        Assert.Equal(context, pane.Find("label[for=decision-context]").TextContent);
        Assert.Equal(decider, pane.Find("label:has(> #decision-decider) > span").TextContent);
        Assert.Contains(answerBy, pane.Find("#request-approval-form").TextContent, StringComparison.Ordinal);
        Assert.Contains(required, pane.Find("#request-approval-form").TextContent, StringComparison.Ordinal);
        Assert.Equal(addOption, pane.Find("#decision-add-option").TextContent.Trim());
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void Asking_sends_the_question_the_options_the_decider_and_the_date()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#review-kind-DecisionRequest").Change(true);
        pane.Find("#decision-question").Change(QUESTION);
        pane.Find("#decision-context").Change("Two quotes came in.");
        pane.Find("#decision-add-option").Click();
        pane.Find("#decision-option-name-0").Change("Vendor A");
        pane.Find("#decision-option-trade-off-0").Change("Cheaper, slower.");
        pane.Find("#decision-decider").Change("1");
        pane.Find("#request-approval-form").Submit();

        DecisionRequestForm sent = Assert.Single(_decisions.Asked);
        Assert.Equal((TASK, QUESTION, "Two quotes came in.", StubReviewService.OMAR.Id), (sent.TaskId, sent.Question, sent.Context, sent.DeciderId));
        DecisionOptionForm option = Assert.Single(sent.Options);
        Assert.Equal(("Vendor A", "Cheaper, slower."), (option.Name, option.TradeOff));
        Assert.NotNull(sent.AnswerBy);
    }

    [Fact]
    public void A_request_without_a_question_or_a_decider_is_refused_beside_them()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#review-kind-DecisionRequest").Change(true);
        pane.Find("#request-approval-form").Submit();

        Assert.Contains("Write your question.", pane.Find("#request-approval-form").TextContent, StringComparison.Ordinal);
        Assert.Contains("Pick who decides.", pane.Find("#request-approval-form").TextContent, StringComparison.Ordinal);
        Assert.Empty(_decisions.Asked);
    }

    [Theory]
    [InlineData("en", "Decision requests", "Required", "Waiting for Sara Nasser to decide.")]
    [InlineData("ar", "طلبات القرار", "مطلوب", "بانتظار قرار Sara Nasser.")]
    public void An_open_request_shows_what_is_asked_and_who_is_waited_on(string code, string heading, string required, string waiting)
    {
        UseLanguage(code);
        Asked(Open() with { CanAnswer = false });

        IRenderedComponent<TaskPane> pane = Show();

        string card = pane.Find($"#decision-{DECISION}").TextContent;
        Assert.Contains(heading, pane.Find("#task-decisions").TextContent, StringComparison.Ordinal);
        Assert.Contains(QUESTION, card, StringComparison.Ordinal);
        Assert.Contains("Two quotes came in.", card, StringComparison.Ordinal);
        Assert.Contains("Cheaper, slower.", card, StringComparison.Ordinal);
        Assert.Contains(required, card, StringComparison.Ordinal);
        Assert.Contains(waiting, pane.Find($"#decision-{DECISION} p.font-medium").TextContent.Replace("⁨", "").Replace("⁩", ""), StringComparison.Ordinal);
        Assert.Empty(pane.FindAll($"#decide-form-{DECISION}"));
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Pick an option", "Write an answer", "None of these, revise", "Decline the proposal")]
    [InlineData("ar", "اختيار أحد الخيارات", "كتابة إجابة", "لا شيء مما سبق، راجِع", "رفض المقترح")]
    public void The_decider_is_offered_the_four_answers(string code, string pick, string answer, string revise, string decline)
    {
        UseLanguage(code);
        Asked(Open());

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal([pick, answer, revise, decline], pane.FindAll($"#decide-outcome-{DECISION} input").Select(choice => choice.GetAttribute("aria-label")));
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void Picking_an_option_sends_it_with_the_version_read()
    {
        UseLanguage("en");
        Asked(Open());
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find($"#decide-outcome-{DECISION}-OptionPicked").Change(true);
        pane.Find($"#decide-option-{DECISION}-32").Change(true);
        pane.Find($"#decide-form-{DECISION}").Submit();

        DecideForm sent = Assert.Single(_decisions.Decisions);
        Assert.Equal((TASK, DECISION, 3, DecisionOutcome.OptionPicked, (long?)32), (sent.TaskId, sent.DecisionRequestId, sent.Version, sent.Outcome, sent.OptionId));
    }

    [Fact]
    public void Declining_without_a_comment_is_refused_before_anything_is_sent()
    {
        UseLanguage("en");
        Asked(Open());
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find($"#decide-outcome-{DECISION}-Declined").Change(true);
        pane.Find($"#decide-form-{DECISION}").Submit();

        Assert.Contains("Write your answer or comment.", pane.Find($"#decide-form-{DECISION}").TextContent, StringComparison.Ordinal);
        Assert.Empty(_decisions.Decisions);
    }

    [Fact]
    public void A_request_sent_back_offers_to_ask_again_with_what_was_asked()
    {
        UseLanguage("en");
        Asked(Answered(DecisionOutcome.RevisionAsked, "Get a third quote.") with { IsOpen = true, IsDecided = false, CanAskAgain = true, CanWithdraw = true });
        IRenderedComponent<TaskPane> pane = Show();

        Assert.Contains("Get a third quote.", pane.Find($"#decision-{DECISION}").TextContent, StringComparison.Ordinal);
        Assert.Equal(QUESTION, pane.Find($"#again-{DECISION}-question").GetAttribute("value"));
        pane.Find($"#ask-again-{DECISION}-form").Submit();

        DecisionRequestForm sent = Assert.Single(_decisions.Asked);
        Assert.Equal((TASK, DECISION, StubReviewService.SARA.Id), (sent.TaskId, sent.DecisionRequestId, sent.DeciderId));
        Assert.NotEqual(new DateOnly(2026, 12, 3), sent.AnswerBy);
    }

    [Fact]
    public void Editing_the_question_keeps_the_rest_of_what_was_asked()
    {
        UseLanguage("en");
        Asked(Open() with { CanAnswer = false, CanChange = true });
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find($"#change-{DECISION}-question").Change("Which vendor, and when?");
        pane.Find($"#change-decision-{DECISION}-form").Submit();

        DecisionRequestForm sent = Assert.Single(_decisions.Changes);
        Assert.Equal((DECISION, "Which vendor, and when?", new DateOnly(2026, 12, 3)), (sent.DecisionRequestId, sent.Question, sent.AnswerBy));
        Assert.Equal(["Vendor A", "Vendor B"], sent.Options.Select(option => option.Name));
    }

    [Fact]
    public void Withdrawing_names_the_request()
    {
        UseLanguage("en");
        Asked(Open() with { CanAnswer = false, CanWithdraw = true });
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find($"#withdraw-decision-{DECISION}").Click();

        WithdrawDecisionRequestForm sent = Assert.Single(_decisions.Withdrawals);
        Assert.Equal((TASK, DECISION), (sent.TaskId, sent.DecisionRequestId));
    }

    [Theory]
    [InlineData("en", "Decision", "asked for a decision", "answered the decision request")]
    [InlineData("ar", "القرار", "طلب قرارًا", "ردّ على طلب القرار")]
    public void An_answered_decision_shows_as_a_field_and_a_card_pinned_above_the_activity(string code, string heading, string asked, string answered)
    {
        UseLanguage(code);
        Asked(Answered(DecisionOutcome.OptionPicked, string.Empty));

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal("Vendor B", pane.Find($"#decision-field-{DECISION}").TextContent.Trim());
        string pinned = pane.Find($"#decision-pinned-{DECISION}").TextContent;
        Assert.Contains(heading, pinned, StringComparison.Ordinal);
        Assert.Contains(QUESTION, pinned, StringComparison.Ordinal);
        Assert.Contains("Vendor B", pinned, StringComparison.Ordinal);
        Assert.Contains(asked, pane.Find("#task-feed").TextContent, StringComparison.Ordinal);
        Assert.Contains(answered, pane.Find("#task-feed").TextContent, StringComparison.Ordinal);
        Assert.Contains("Two quotes came in.", pane.Find("#task-feed").TextContent, StringComparison.Ordinal);
        Assert.Contains("Cheaper, slower.", pane.Find("#task-feed").TextContent, StringComparison.Ordinal);
        Assert.Empty(pane.FindAll("#task-decisions"));
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "changed the decision request", "withdrew the decision request")]
    [InlineData("ar", "غيّر طلب القرار", "سحب طلب القرار")]
    public void The_history_says_who_changed_and_withdrew_a_request(string code, string changed, string withdrawn)
    {
        UseLanguage(code);
        _history.History.Add(Entry(ActivityKind.DecisionWithdrawn));
        _history.History.Add(Entry(ActivityKind.DecisionChanged));
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#feed-mode-Reviews").Change(true);

        string feed = pane.Find("#task-feed").TextContent;
        Assert.Contains(changed, feed, StringComparison.Ordinal);
        Assert.Contains(withdrawn, feed, StringComparison.Ordinal);
    }

    [Fact]
    public void A_decision_on_a_request_changed_meanwhile_is_refused_on_the_form()
    {
        UseLanguage("en");
        Asked(Open());
        _decisions.Refusal = Refusal.DecisionChanged;
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find($"#decide-outcome-{DECISION}-OptionPicked").Change(true);
        pane.Find($"#decide-option-{DECISION}-31").Change(true);
        pane.Find($"#decide-form-{DECISION}").Submit();

        Assert.Contains("The request changed while you were reading it.", pane.Find($"#decide-form-{DECISION}").TextContent, StringComparison.Ordinal);
    }

    private static ActivityView Entry(ActivityKind kind) => new(new(8, "Mona Al-Saud", "mona@alnoor.example"), ASKED, kind, null, QUESTION, null);

    private static DecisionRoundView Round(DecisionOutcome? outcome, string answer) =>
        new(1, new(8, "Mona Al-Saud", "mona@alnoor.example"), StubReviewService.SARA, QUESTION, "Two quotes came in.", new DateOnly(2026, 12, 3),
            [new(31, "Vendor A", "Cheaper, slower."), new(32, "Vendor B", string.Empty, outcome == DecisionOutcome.OptionPicked)],
            ASKED, outcome, answer, outcome is null ? null : ASKED.AddDays(1));

    private static DecisionRequestView Open() => new(DECISION, 3, true, true, true, false, [Round(null, string.Empty)], true);

    private static DecisionRequestView Answered(DecisionOutcome outcome, string answer) =>
        new(DECISION, 4, true, false, false, true, [Round(outcome, answer)]);

    private void Asked(DecisionRequestView decision) => _tasks.Tasks[TASK] = _tasks.Tasks[TASK] with { DecisionRequests = [decision] };

    private IRenderedComponent<TaskPane> Show() => Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, TASK));
}
