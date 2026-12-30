using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Decisions;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Reviews;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class TaskDecisionTests : LocalisedContextBase
{
    private const long TASK = 21;
    private const long DECISION = 7;
    private const string QUESTION = "Which vendor do we book?";

    private static readonly DateTimeOffset ASKED = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly StubBrowserElements _elements = new();
    private readonly StubChangeFeed _changes = new();

    public TaskDecisionTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IChangeFeed>(_changes);
    }

    [Theory]
    [InlineData("en", "Approval", "Decision", "Question", "Context", "Decider", "to decide by", "Required: the task cannot be completed while this is open", "Add option")]
    [InlineData("ar", "موافقة", "قرار", "السؤال", "السياق", "صاحب القرار", "اتخاذ القرار في موعد أقصاه", "مطلوب: لا يمكن إكمال المهمة ما دام هذا الطلب مفتوحًا", "إضافة خيار")]
    public void Request_approval_offers_a_Work_review_and_a_Decision_request(
        string code, string work, string decision, string question, string context, string decider, string answerBy, string required, string addOption)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#request-approval-open").Click();

        Assert.Equal([work, decision], pane.FindAll("#review-kind input").Select(choice => choice.GetAttribute("aria-label")));
        pane.Find("#review-kind-DecisionRequest").Change(true);

        Assert.Empty(pane.FindAll("#review-reviewers-0"));
        Assert.Equal(question, pane.Find("label[for=decision-question]").TextContent);
        Assert.Equal(context, pane.Find("#decision-context-label").TextContent);
        Assert.Equal(decider, pane.Find("#decision-decider").GetAttribute("aria-label"));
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

        pane.Find("#request-approval-open").Click();
        pane.Find("#review-kind-DecisionRequest").Change(true);
        pane.Find("#decision-question").Change(QUESTION);
        pane.Find("#decision-context").Input("Two quotes came in.");
        pane.Find("#decision-add-option").Click();
        Assert.Equal("Option 1", pane.Find("#decision-option-0 > .asked-part-band > h4").TextContent);
        Assert.Empty(pane.FindAll("#request-approval details"));
        pane.Find("#decision-option-name-0").Change("Vendor A");
        pane.Find("#decision-option-trade-off-0").Change("Cheaper, slower.");
        pane.Pick("decision-decider", 0);
        pane.Find("#request-approval-form").Submit();
        Assert.Equal("Add another option, or remove this one.", pane.Find("#decision-options-refusal").TextContent);
        Assert.Empty(Server.CallsTo<IDecisionRequestService>(service => service.AskAsync(default!, default)));
        pane.Find("#decision-add-option").Click();
        Assert.Empty(pane.FindAll("#decision-options-refusal"));
        pane.Find("#decision-option-name-1").Change("Vendor B");
        pane.Find("#request-approval-form").Submit();

        DecisionRequestForm sent = Assert.Single(Server.Sent<IDecisionRequestService, DecisionRequestForm>(service => service.AskAsync(default!, default)));
        Assert.Equal((TASK, QUESTION, "Two quotes came in.", DefaultServerAnswers.OMAR.Id), (sent.TaskId, sent.Question, sent.Context, sent.DeciderId));
        Assert.Equal([("Vendor A", "Cheaper, slower."), ("Vendor B", string.Empty)], sent.Options.Select(option => (option.Name, option.TradeOff)));
        Assert.NotNull(sent.AnswerBy);
    }

    [Fact]
    public void Removing_an_option_moves_focus_to_the_next_one_or_to_the_Add_button()
    {
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#request-approval-open").Click();
        pane.Find("#review-kind-DecisionRequest").Change(true);
        pane.Find("#decision-add-option").Click();
        pane.Find("#decision-add-option").Click();

        pane.Find("#decision-remove-option-0").Click();
        Assert.Equal("decision-option-0", _elements.Focused[^1]);
        Assert.Equal("-1", pane.Find("#decision-option-0").GetAttribute("tabindex"));

        pane.Find("#decision-remove-option-0").Click();
        Assert.Equal("decision-add-option", _elements.Focused[^1]);
    }

    [Fact]
    public void A_request_without_a_question_or_a_decider_is_refused_beside_them()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#request-approval-open").Click();
        pane.Find("#review-kind-DecisionRequest").Change(true);
        pane.Find("#request-approval-form").Submit();

        Assert.Contains("Write your question.", pane.Find("#request-approval-form").TextContent, StringComparison.Ordinal);
        Assert.Contains("Pick who decides.", pane.Find("#request-approval-form").TextContent, StringComparison.Ordinal);
        Assert.Empty(Server.CallsTo<IDecisionRequestService>(service => service.AskAsync(default!, default)));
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
        Assert.Contains(heading, pane.Find("#task-other-decisions").TextContent, StringComparison.Ordinal);
        Assert.Contains(QUESTION, card, StringComparison.Ordinal);
        Assert.Contains("Two quotes came in.", card, StringComparison.Ordinal);
        Assert.Contains("Cheaper, slower.", card, StringComparison.Ordinal);
        Assert.Contains(required, card, StringComparison.Ordinal);
        Assert.Contains(waiting, pane.Find($"#decision-{DECISION} p.font-medium").TextContent.Replace("⁨", "").Replace("⁩", ""), StringComparison.Ordinal);
        Assert.Empty(pane.FindAll($"#decide-form-{DECISION}"));
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Write an answer", "None of these, revise", "Decline the proposal")]
    [InlineData("ar", "كتابة إجابة", "لا شيء مما سبق، راجِع", "رفض المقترح")]
    public void The_decider_is_offered_the_options_and_the_three_other_answers(string code, string answer, string revise, string decline)
    {
        UseLanguage(code);
        Asked(Open());

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal([$"decide-option-{DECISION}-31", $"decide-option-{DECISION}-32"], pane.FindAll($"#decide-form-{DECISION} input.radio").Select(option => option.Id));
        Assert.Equal([answer, revise, decline], pane.FindAll($"#decide-outcome-{DECISION} input").Select(choice => choice.GetAttribute("aria-label")));
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void Picking_an_option_sends_it_with_the_version_read()
    {
        UseLanguage("en");
        Asked(Open());
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find($"#decide-outcome-{DECISION}-Declined").Change(true);
        pane.Find($"#decide-option-{DECISION}-32").Change(true);
        pane.Find($"#decide-form-{DECISION}").Submit();

        DecideForm sent = Assert.Single(Server.Sent<IDecisionRequestService, DecideForm>(service => service.DecideAsync(default!, default)));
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
        Assert.Empty(Server.CallsTo<IDecisionRequestService>(service => service.DecideAsync(default!, default)));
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

        DecisionRequestForm sent = Assert.Single(Server.Sent<IDecisionRequestService, DecisionRequestForm>(service => service.AskAsync(default!, default)));
        Assert.Equal((TASK, DECISION, DefaultServerAnswers.SARA.Id), (sent.TaskId, sent.DecisionRequestId, sent.DeciderId));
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

        DecisionRequestForm sent = Assert.Single(Server.Sent<IDecisionRequestService, DecisionRequestForm>(service => service.ChangeAsync(default!, default)));
        Assert.Equal((DECISION, "Which vendor, and when?", new DateOnly(2026, 12, 3)), (sent.DecisionRequestId, sent.Question, sent.AnswerBy));
        Assert.Equal(["Vendor A", "Vendor B"], sent.Options.Select(option => option.Name));
    }

    [Theory]
    [InlineData("en", "Withdraw the question?", "Sara Nasser will no longer be asked to decide this.", "Keep question")]
    [InlineData("ar", "سحب السؤال؟", "لن يُطلب من Sara Nasser اتخاذ هذا القرار بعد الآن.", "إبقاء السؤال")]
    public void Withdrawing_asks_first_and_names_who_is_no_longer_asked(string code, string title, string words, string keep)
    {
        UseLanguage(code);
        Asked(Open() with { CanAnswer = false, CanWithdraw = true });
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find($"#withdraw-decision-{DECISION}").Click();

        Assert.Empty(Server.CallsTo<IDecisionRequestService>(service => service.WithdrawAsync(default!, default)));
        string dialog = pane.Find($"#withdraw-decision-{DECISION}-dialog").TextContent.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty);
        Assert.All([title, words, keep], part => Assert.Contains(part, dialog, StringComparison.Ordinal));
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void Withdrawing_names_the_request()
    {
        UseLanguage("en");
        Asked(Open() with { CanAnswer = false, CanWithdraw = true });
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find($"#withdraw-decision-{DECISION}-confirm").Click();

        WithdrawDecisionRequestForm sent = Assert.Single(Server.Sent<IDecisionRequestService, WithdrawDecisionRequestForm>(service => service.WithdrawAsync(default!, default)));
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

        Assert.Equal(QUESTION, pane.Find($"#decision-show-{DECISION}").TextContent.Trim());
        Assert.Equal("Vendor B", pane.Find($"#decision-field-{DECISION} p").TextContent.Trim());
        string pinned = pane.Find($"#decision-pinned-{DECISION}").TextContent;
        Assert.Contains(heading, pinned, StringComparison.Ordinal);
        Assert.Contains(QUESTION, pinned, StringComparison.Ordinal);
        Assert.Contains("Vendor B", pinned, StringComparison.Ordinal);
        Assert.Contains(asked, pane.Find("#task-feed").TextContent, StringComparison.Ordinal);
        Assert.Contains(answered, pane.Find("#task-feed").TextContent, StringComparison.Ordinal);
        Assert.Contains("Two quotes came in.", pane.Find("#task-feed").TextContent, StringComparison.Ordinal);
        Assert.Contains("Cheaper, slower.", pane.Find("#task-feed").TextContent, StringComparison.Ordinal);
        Assert.Empty(pane.FindAll("#task-decisions, #task-other-decisions"));
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void The_question_of_an_answered_decision_leads_to_its_pinned_card()
    {
        UseLanguage("en");
        Asked(Answered(DecisionOutcome.OptionPicked, string.Empty));

        Show().Find($"#decision-show-{DECISION}").Click();

        Assert.Equal($"decision-pinned-{DECISION}", _elements.Focused[^1]);
    }

    [Theory]
    [InlineData("en", "changed the decision request", "withdrew the decision request")]
    [InlineData("ar", "غيّر طلب القرار", "سحب طلب القرار")]
    public void The_history_says_who_changed_and_withdrew_a_request(string code, string changed, string withdrawn)
    {
        UseLanguage(code);
        Server.AnswerActivity([.. DefaultServerAnswers.ACTIVITY, Entry(ActivityKind.DecisionWithdrawn), Entry(ActivityKind.DecisionChanged)]);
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
        Server.Refuse<IDecisionRequestService>(service => service.DecideAsync(default!, default), Refusal.DecisionChanged);
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find($"#decide-option-{DECISION}-31").Change(true);
        pane.Find($"#decide-form-{DECISION}").Submit();

        Assert.Contains("The request changed while you were reading it.", pane.Find($"#decide-form-{DECISION}").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Waiting for", "Route")]
    [InlineData("ar", "بانتظار توجيه", "توجيه")]
    public void A_team_routed_decision_shows_its_team_and_route_action_in_both_languages(string language, string waitingText, string routeText)
    {
        UseLanguage(language);
        TeamSummary design = new(3, "Design", null, TeamRights.NONE);
        Server.Answer<IDecisionRequestService, IReadOnlyList<PersonSummary>>(service => service.GetRouteCandidatesAsync(0, 0, default), [DefaultServerAnswers.OMAR]);
        DecisionRoundView unrouted = new(1, new(8, "Mona Al-Saud", "mona@alnoor.example"), null, QUESTION, string.Empty, new(new DateOnly(2026, 12, 3), 2), [], ASKED, Team: design);
        Asked(new DecisionRequestView(DECISION, 3, true, true, true, false, [unrouted], CanRoute: true));

        IRenderedComponent<TaskPane> pane = Show();

        string card = pane.Find($"#decision-{DECISION}").TextContent;
        Assert.Contains(waitingText, card, StringComparison.Ordinal);
        Assert.Contains("Design", card, StringComparison.Ordinal);
        Assert.Contains(routeText, pane.Find($"#route-decision-{DECISION}-open").TextContent, StringComparison.Ordinal);

        pane.Pick($"route-decision-target-{DECISION}", 0);
        pane.Find($"#route-decision-{DECISION}-form").Submit();
        Assert.Single(Server.Sent<IDecisionRequestService, RouteDecisionForm>(service => service.RouteAsync(default!, default)));
    }

    [Fact]
    public void An_unanswered_request_withdrawn_goes_before_the_server_answers_and_returns_when_that_is_refused()
    {
        UseLanguage("en");
        TaskCompletionSource<object?> withdrawing = Server.Hold<IDecisionRequestService>(service => service.WithdrawAsync(default!, default));
        Asked(Open() with { CanAnswer = false, CanWithdraw = true });
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find($"#withdraw-decision-{DECISION}-confirm").Click();

        pane.WaitForAssertion(() => Assert.True(pane.Find($"#decision-{DECISION}").HasAttribute("hidden")));
        withdrawing.SetException(new RefusedException(Refusal.UnknownDecision));
        pane.WaitForAssertion(() => Assert.False(pane.Find($"#decision-{DECISION}").HasAttribute("hidden")));
        Assert.NotEmpty(pane.FindAll($"#decision-{DECISION} [role=alert]"));
    }

    [Theory]
    [InlineData("en", "withdrawn", "The question was withdrawn. Your answer was not sent.")]
    [InlineData("ar", "withdrawn", "سُحب السؤال. لم تُرسل إجابتك.")]
    [InlineData("en", "answered", "The question was already answered. Your answer was not sent.")]
    [InlineData("ar", "answered", "أُجيب عن السؤال من قبل. لم تُرسل إجابتك.")]
    [InlineData("en", "sent back", "The question was already answered. Your answer was not sent.")]
    [InlineData("en", "handed on", "The question no longer waits for your answer, which was not sent.")]
    [InlineData("ar", "handed on", "لم يعد السؤال ينتظر إجابتك، ولم تُرسل.")]
    public async Task A_typed_answer_stays_to_copy_or_discard_once_the_question_no_longer_takes_it(string code, string ending, string words)
    {
        UseLanguage(code);
        Asked(Open());
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find($"#decide-answer-{DECISION}").Input("Vendor B, for the paper.");

        Asked(ending switch
        {
            "withdrawn" => Open().Withdrawn(),
            "answered" => Answered(DecisionOutcome.OptionPicked, string.Empty),
            "sent back" => Answered(DecisionOutcome.RevisionAsked, "Ask for a third.") with { IsOpen = true, IsDecided = false },
            _ => Open() with { CanAnswer = false },
        });
        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));

        pane.WaitForAssertion(() => Assert.Equal(words, pane.Find($"#decision-left-{DECISION}-ending").TextContent));
        Assert.Contains("Vendor B, for the paper.", pane.Find($"#task-decisions #decision-left-{DECISION}").TextContent, StringComparison.Ordinal);
        Assert.False(pane.Find("#task-decisions").HasAttribute("hidden"));
        Assert.Empty(pane.FindAll($"#decide-form-{DECISION}"));
        AssertFitsAPhone(pane);

        pane.Find($"#decision-left-{DECISION}-discard").Click();
        Assert.Empty(pane.FindAll("#task-decisions"));
    }

    [Theory]
    [InlineData("en", "The question no longer waits for your answer, which was not sent.", "Your answer", "Copy: Your answer")]
    [InlineData("ar", "لم يعد السؤال ينتظر إجابتك، ولم تُرسل.", "إجابتك", "نسخ: إجابتك")]
    public async Task A_typed_answer_outlasts_the_sight_of_the_task_and_nothing_else_of_it_does(string code, string words, string name, string copy)
    {
        UseLanguage(code);
        Asked(Open());
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find($"#decide-answer-{DECISION}").Input("Vendor B, for the paper.");

        await LoseSightAsync(pane);

        pane.WaitForAssertion(() => Assert.Equal(words, pane.Find($"#decision-left-{DECISION}-ending").TextContent));
        Assert.Contains("Vendor B, for the paper.", pane.Find($"#decision-left-{DECISION}").TextContent, StringComparison.Ordinal);
        Assert.Contains(name, pane.Find($"#decision-left-{DECISION}").TextContent, StringComparison.Ordinal);
        Assert.Equal(copy, WithoutIsolates(pane.Find($"#decision-left-{DECISION}-copy").GetAttribute("aria-label")!));
        Assert.DoesNotContain(QUESTION, pane.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain(DefaultServerAnswers.SETUP_TASK_DETAIL.Name, pane.Markup, StringComparison.Ordinal);
        AssertFitsAPhone(pane);

        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        string address = navigation.Uri;
        await pane.InvokeAsync(() => navigation.NavigateTo("/teams"));
        Assert.Equal((address, $"decision-left-{DECISION}-leave-dialog"), (navigation.Uri, _elements.OpenedDialogs[^1]));

        pane.Find($"#decision-left-{DECISION}-discard").Click();
        Assert.Empty(pane.FindAll("#task-decisions"));
        await pane.InvokeAsync(() => navigation.NavigateTo("/teams"));
        Assert.EndsWith("/teams", navigation.Uri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_answer_refused_once_the_task_is_out_of_sight_stays()
    {
        UseLanguage("en");
        TaskCompletionSource<object?> deciding = Server.Hold<IDecisionRequestService>(service => service.DecideAsync(default!, default));
        IRenderedComponent<TaskPane> pane = ShowAnswering();

        await LoseSightAsync(pane);
        Assert.Empty(pane.FindAll("#task-decisions"));
        deciding.SetException(new RefusedException(Refusal.UnknownTask));

        pane.WaitForAssertion(() => Assert.Contains("Vendor B.", pane.Find($"#decision-left-{DECISION}").TextContent, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("en", "Pick today or a later day.")]
    [InlineData("ar", "اختر اليوم أو يومًا بعده.")]
    public async Task A_question_being_changed_keeps_its_past_date_and_takes_no_other(string code, string refused)
    {
        UseLanguage(code);
        DateOnly standing = new(2020, 1, 6);
        Asked(Open() with { CanAnswer = false, CanChange = true, Rounds = [Round(null, string.Empty) with { AnswerDue = new(standing, 2) }] });
        IRenderedComponent<TaskPane> pane = Show();

        await pane.PickDateAsync($"change-{DECISION}-answer-by", standing.AddDays(1));
        Assert.Equal(refused, pane.Find($"#change-{DECISION}-answer-by-refusal").TextContent);
        pane.Find($"#change-decision-{DECISION}-form").Submit();
        Assert.Empty(Server.CallsTo<IDecisionRequestService>(service => service.ChangeAsync(default!, default)));

        await pane.PickDateAsync($"change-{DECISION}-answer-by", standing);
        Assert.Empty(pane.FindAll($"#change-{DECISION}-answer-by-refusal"));
        pane.Find($"#change-decision-{DECISION}-form").Submit();
        Assert.Equal(standing, Assert.Single(Server.Sent<IDecisionRequestService, DecisionRequestForm>(service => service.ChangeAsync(default!, default))).AnswerBy);
    }

    [Fact]
    public async Task An_answer_sent_leaves_nothing_behind()
    {
        UseLanguage("en");
        TaskCompletionSource<object?> deciding = Server.Hold<IDecisionRequestService>(service => service.DecideAsync(default!, default));
        IRenderedComponent<TaskPane> pane = ShowAnswering();

        Asked(Answered(DecisionOutcome.Answered, "Vendor B."));
        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));
        Assert.Empty(pane.FindAll($"#decision-left-{DECISION}"));
        deciding.SetResult(null);

        pane.WaitForElement($"#decision-pinned-{DECISION}");
        Assert.Empty(pane.FindAll($"#decision-left-{DECISION}"));
    }

    private static string WithoutIsolates(string text) => string.Concat(text.Where(letter => letter is not ('\u2068' or '\u2069')));

    private static ActivityView Entry(ActivityKind kind) => new(new PersonSummary(8, "Mona Al-Saud", "mona@alnoor.example").AsActor(), ASKED, kind, null, QUESTION, null);

    private static DecisionRoundView Round(DecisionOutcome? outcome, string answer) =>
        new(1, new(8, "Mona Al-Saud", "mona@alnoor.example"), DefaultServerAnswers.SARA, QUESTION, "Two quotes came in.", new(new DateOnly(2026, 12, 3), 2),
            [new(31, "Vendor A", "Cheaper, slower."), new(32, "Vendor B", string.Empty, outcome == DecisionOutcome.OptionPicked)],
            ASKED, outcome, answer, outcome is null ? null : ASKED.AddDays(1));

    private static DecisionRequestView Open() => new(DECISION, 3, true, true, true, false, [Round(null, string.Empty)], true);

    private static DecisionRequestView Answered(DecisionOutcome outcome, string answer) =>
        new(DECISION, 4, true, false, false, true, [Round(outcome, answer)]);

    private void Asked(DecisionRequestView decision) =>
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { DecisionRequests = [decision] });

    /// <summary>Has the open task refuse to be read from now on, and tells the pane that it changed.</summary>
    private Task LoseSightAsync(IRenderedComponent<TaskPane> pane)
    {
        Server.Refuse<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), Refusal.UnknownTask);
        return pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));
    }

    /// <summary>The pane once the person sent "Vendor B." in answer to the open question.</summary>
    private IRenderedComponent<TaskPane> ShowAnswering()
    {
        Asked(Open());
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find($"#decide-outcome-{DECISION}-Answered").Change(true);
        pane.Find($"#decide-answer-{DECISION}").Input("Vendor B.");
        pane.Find($"#decide-form-{DECISION}").Submit();
        return pane;
    }

    private IRenderedComponent<TaskPane> Show() => Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, TASK));
}
