using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Intake;
using Hasana.Application.Comments;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed partial class TaskReviewTests : LocalisedContextBase
{
    private const long TASK = 21;

    private static readonly DateTimeOffset SUBMITTED = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly StubTaskService _tasks = new();
    private readonly StubReviewService _reviews = new();

    public TaskReviewTests()
    {
        Services.AddSingleton<ITaskService>(_tasks);
        Services.AddSingleton<IReviewService>(_reviews);
        Services.AddSingleton<IProjectService>(new StubProjectService());
        Services.AddSingleton<ITaskHomeService>(new StubTaskHomeService());
        Services.AddSingleton<ICustomFieldService>(new StubCustomFieldService());
        Services.AddSingleton<ITagService>(new StubTagService());
        Services.AddSingleton<IFollowerService>(new StubFollowerService());
        Services.AddSingleton<IIntakeService>(new StubIntakeService());
        Services.AddSingleton<ICommentService>(new StubCommentService());
        Services.AddSingleton<ITaskActivityService>(new StubTaskActivityService());
        Services.AddSingleton<ITeamService>(new StubTeamService());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
    }

    [Theory]
    [InlineData("en", "Request approval", "Reviewers", "Approval rule", "All reviewers", "Any one reviewer", "A number of reviewers", "Approvals needed")]
    [InlineData("ar", "طلب الموافقة", "المراجعون", "قاعدة الموافقة", "جميع المراجعين", "أي مراجع واحد", "عدد من المراجعين", "عدد الموافقات المطلوبة")]
    public void Request_approval_asks_for_reviewers_and_the_rule_with_no_default_reviewer(
        string code, string title, string reviewers, string rule, string all, string any, string number, string needed)
    {
        UseLanguage(code);

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(title, pane.Find("#request-approval-open").TextContent.Trim());
        Assert.Equal(reviewers, pane.Find("label:has(> #review-reviewers) > span").TextContent);
        Assert.Empty(pane.FindAll("#review-reviewers-picked li"));
        Assert.Equal(rule, pane.Find("label:has(> #review-rule) > span").TextContent);
        Assert.Equal([all, any, number], pane.FindAll("#review-rule option").Select(option => option.TextContent));
        Assert.Empty(pane.FindAll("#review-approvals"));
        pane.Find("#review-rule").Change("2");
        Assert.Equal(needed, pane.Find("label[for=review-approvals]").TextContent.Trim());
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void Request_approval_sends_the_reviewers_picked_and_the_rule()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#review-reviewers").Change("2");
        pane.Find("#review-reviewers").Change("1");
        pane.Find("#review-rule").Change("2");
        pane.Find("#review-approvals").Change("1");
        pane.Find("#request-approval-form").Submit();

        RequestApprovalForm sent = Assert.Single(_reviews.Requests);
        Assert.Equal((TASK, ApprovalRule.AtLeast, 1), (sent.TaskId, sent.Rule, sent.ApprovalsAsked));
        Assert.Equal([StubReviewService.SARA.Id, StubReviewService.OMAR.Id], sent.ReviewerIds);
    }

    [Fact]
    public void A_request_with_nobody_picked_is_refused_beside_the_reviewers_before_anything_is_sent()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#request-approval-form").Submit();

        Assert.Equal("Pick at least one reviewer.", pane.Find("#review-reviewers-refusal").TextContent);
        Assert.Empty(_reviews.Requests);
    }

    [Theory]
    [InlineData(false, WorkStatus.ToDo)]
    [InlineData(true, WorkStatus.Done)]
    public void Request_approval_is_not_offered_to_a_reader_or_on_a_closed_task(bool canEdit, WorkStatus status)
    {
        UseLanguage("en");
        _tasks.Tasks[TASK] = _tasks.Tasks[TASK] with { CanEdit = canEdit, Status = status };

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Empty(pane.FindAll("#request-approval-open"));
        Assert.Empty(pane.FindAll("#task-review"));
    }

    [Theory]
    [InlineData("en", "2 of 3 approved · waiting on Sara Nasser")]
    [InlineData("ar", "موافقتان من 3 · بانتظار Sara Nasser")]
    public void The_header_says_how_many_approved_and_who_is_waited_on(string code, string header)
    {
        UseLanguage(code);
        Reviewed(Review(ReviewOutcome.Pending) with { Approvals = 2, ApprovalsNeeded = 3, WaitingOn = [StubReviewService.SARA] });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(header, HeaderOf(pane));
        Assert.Equal("Sara Nasser", pane.Find("#task-review-status bdi[dir=auto]").TextContent);
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", 0, 1, "0 of 3 approved · waiting on Sara Nasser")]
    [InlineData("en", 1, 2, "1 of 3 approved · waiting on Sara Nasser and Omar Salem")]
    [InlineData("en", 3, 3, "3 of 3 approved · waiting on Sara Nasser, Omar Salem and 1 other")]
    [InlineData("en", 3, 4, "3 of 3 approved · waiting on Sara Nasser, Omar Salem and 2 others")]
    [InlineData("ar", 0, 1, "لا موافقات بعد من أصل 3 · بانتظار Sara Nasser")]
    [InlineData("ar", 1, 2, "موافقة واحدة من 3 · بانتظار Sara Nasser وOmar Salem")]
    [InlineData("ar", 3, 3, "3 موافقات من 3 · بانتظار Sara Nasser وOmar Salem وشخص آخر")]
    [InlineData("ar", 11, 4, "11 موافقةً من 3 · بانتظار Sara Nasser وOmar Salem وشخصين آخرين")]
    [InlineData("ar", 100, 5, "100 موافقة من 3 · بانتظار Sara Nasser وOmar Salem و3 أشخاص آخرين")]
    [InlineData("ar", 2, 13, "موافقتان من 3 · بانتظار Sara Nasser وOmar Salem و11 شخصًا آخر")]
    public void The_header_counts_in_each_languages_plurals(string code, int approvals, int waiting, string header)
    {
        UseLanguage(code);
        PersonSummary[] people =
        [
            StubReviewService.SARA, StubReviewService.OMAR,
            .. Enumerable.Range(1, 11).Select(index => new PersonSummary(100 + index, $"Person {index}", string.Empty)),
        ];
        Reviewed(Review(ReviewOutcome.Pending) with { Approvals = approvals, ApprovalsNeeded = 3, WaitingOn = people.Take(waiting).ToList() });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(header, HeaderOf(pane));
    }

    [Theory]
    [InlineData("en", ReviewOutcome.Approved, false, "2 of 2 approved")]
    [InlineData("ar", ReviewOutcome.Approved, false, "موافقتان من 2")]
    [InlineData("en", ReviewOutcome.ChangesRequested, false, "Changes requested by Sara Nasser")]
    [InlineData("ar", ReviewOutcome.ChangesRequested, false, "طُلبت تعديلات من Sara Nasser")]
    [InlineData("en", ReviewOutcome.Rejected, true, "Rejected by Sara Nasser")]
    [InlineData("ar", ReviewOutcome.Rejected, false, "رُفض العمل من Sara Nasser")]
    [InlineData("en", ReviewOutcome.Pending, true, "Review withdrawn")]
    [InlineData("ar", ReviewOutcome.Pending, true, "سُحبت المراجعة")]
    public void The_header_says_how_a_round_ended(string code, ReviewOutcome outcome, bool isOver, string header)
    {
        UseLanguage(code);
        Verdict verdict = outcome == ReviewOutcome.Rejected ? Verdict.Reject : outcome == ReviewOutcome.ChangesRequested ? Verdict.RequestChanges : Verdict.Approve;
        Reviewed(Review(outcome) with
        {
            IsOver = isOver,
            Approvals = 2,
            ApprovalsNeeded = 2,
            Rounds = [new ReviewRoundView(1, SUBMITTED, [new VerdictView(StubReviewService.SARA, verdict, "Darker", SUBMITTED)])],
        });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(header, HeaderOf(pane));
    }

    [Theory]
    [InlineData("en", "Review", "Request changes", "Waiting", "Round 1", "Reject")]
    [InlineData("ar", "المراجعة", "طلب تعديلات", "بالانتظار", "الجولة 1", "رفض")]
    public void The_review_lists_each_reviewers_answer_and_keeps_earlier_rounds(string code, string heading, string changes, string waiting, string round, string reject)
    {
        UseLanguage(code);
        Reviewed(Review(ReviewOutcome.ChangesRequested) with
        {
            Rounds =
            [
                new ReviewRoundView(1, SUBMITTED, [new VerdictView(StubReviewService.OMAR, Verdict.Reject, "Start over", SUBMITTED)]),
                new ReviewRoundView(2, SUBMITTED, [new VerdictView(StubReviewService.SARA, Verdict.RequestChanges, "Darker", SUBMITTED)]),
            ],
        });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(heading, pane.Find("#task-review h3").TextContent.Trim());
        IElement sara = pane.Find($"#reviewer-{StubReviewService.SARA.Id}");
        Assert.Equal(changes, sara.QuerySelector(".status-badge")!.TextContent.Trim());
        Assert.Contains("Darker", sara.TextContent);
        Assert.Equal(waiting, pane.Find($"#reviewer-{StubReviewService.OMAR.Id} .status-badge").TextContent.Trim());
        Assert.Equal(round, pane.Find("#review-round-1 h4").TextContent.Trim());
        Assert.Equal(reject, pane.Find("#review-round-1 .status-badge").TextContent.Trim());
        Assert.Contains("Start over", pane.Find("#review-round-1").TextContent);
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Approve", "Request changes", "Reject", "Comment", "Send verdict", "A comment says why.")]
    [InlineData("ar", "موافقة", "طلب تعديلات", "رفض", "تعليق", "إرسال القرار", "اكتب تعليقًا يوضّح السبب.")]
    public void A_reviewer_picks_a_verdict_and_an_objection_needs_a_comment(
        string code, string approve, string changes, string reject, string comment, string send, string missing)
    {
        UseLanguage(code);
        Reviewed(Review(ReviewOutcome.Pending) with { CanAnswer = true });
        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal([approve, changes, reject, comment], pane.FindAll("#verdict-choice input").Select(choice => choice.GetAttribute("aria-label")));
        Assert.Equal(send, pane.Find("#verdict-form button[type=submit]").TextContent);
        pane.Find("#verdict-choice-RequestChanges").Change(true);
        pane.Find("#verdict-form").Submit();
        Assert.Equal(missing, pane.Find("#verdict-comment-refusal").TextContent);
        Assert.Empty(_reviews.Verdicts);
        pane.Find("#verdict-comment").Change("Darker");
        pane.Find("#verdict-form").Submit();

        VerdictForm sent = Assert.Single(_reviews.Verdicts);
        Assert.Equal((TASK, 1, Verdict.RequestChanges, "Darker"), (sent.TaskId, sent.Round, sent.Verdict, sent.Comment));
    }

    [Fact]
    public void Approve_needs_no_comment_and_only_a_reviewer_still_waited_on_is_asked()
    {
        UseLanguage("en");
        Reviewed(Review(ReviewOutcome.Pending) with { CanAnswer = true });
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#verdict-form").Submit();

        Assert.Equal(Verdict.Approve, Assert.Single(_reviews.Verdicts).Verdict);
        Reviewed(Review(ReviewOutcome.Pending));
        Assert.Empty(Show().FindAll("#verdict-form"));
    }

    [Theory]
    [InlineData("en", "Request approval again")]
    [InlineData("ar", "طلب الموافقة من جديد")]
    public void Whoever_may_resubmit_asks_the_same_reviewers_again(string code, string text)
    {
        UseLanguage(code);
        Reviewed(Review(ReviewOutcome.ChangesRequested) with { CanResubmit = true });
        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(text, pane.Find("#resubmit-review").TextContent.Trim());
        pane.Find("#resubmit-review").Click();

        Assert.Equal([TASK], _reviews.Resubmissions);
    }

    [Theory]
    [InlineData("en", "Edit request", "Save request", "Cancel request")]
    [InlineData("ar", "تعديل الطلب", "حفظ الطلب", "إلغاء الطلب")]
    public void A_request_is_edited_from_how_it_stands_or_cancelled(string code, string edit, string save, string cancel)
    {
        UseLanguage(code);
        Reviewed(Review(ReviewOutcome.Pending) with { Reviewers = [StubReviewService.SARA], Rule = ApprovalRule.AtLeast, ApprovalsNeeded = 1, CanChange = true, CanCancel = true });
        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(edit, pane.Find("#change-review-open").TextContent.Trim());
        Assert.Equal(save, pane.Find("#change-review-form button[type=submit]").TextContent.Trim());
        Assert.Equal(cancel, pane.Find("#cancel-review").TextContent.Trim());
        Assert.Equal("1", pane.Find("#review-approvals").GetAttribute("value"));
        AssertFitsAPhone(pane);
        pane.Find("#review-reviewers").Change("1");
        pane.Find($"#review-reviewers-remove-{StubReviewService.SARA.Id}").Click();
        pane.Find("#review-rule").Change("0");
        pane.Find("#change-review-form").Submit();

        RequestApprovalForm sent = Assert.Single(_reviews.Changes);
        Assert.Equal((TASK, ApprovalRule.All), (sent.TaskId, sent.Rule));
        Assert.Equal([StubReviewService.OMAR.Id], sent.ReviewerIds);
        pane.Find("#cancel-review").Click();
        Assert.Equal([TASK], _reviews.Cancellations);
    }

    [Fact]
    public void Editing_and_cancelling_are_not_offered_to_a_reader_and_a_removed_reviewers_words_stay()
    {
        UseLanguage("en");
        Reviewed(Review(ReviewOutcome.Pending) with
        {
            Reviewers = [StubReviewService.OMAR],
            WaitingOn = [StubReviewService.OMAR],
            Rounds = [new ReviewRoundView(1, SUBMITTED, [new VerdictView(StubReviewService.SARA, Verdict.Comment, "Looking", SUBMITTED)])],
        });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Empty(pane.FindAll("#change-review-open, #cancel-review"));
        Assert.Contains("Looking", pane.Find($"#reviewer-{StubReviewService.SARA.Id}").TextContent);
        Assert.Empty(pane.FindAll($"#reviewer-{StubReviewService.SARA.Id} .status-badge"));
    }

    [Fact]
    public void What_the_server_refuses_a_resubmission_for_shows_by_the_review()
    {
        UseLanguage("en");
        Reviewed(Review(ReviewOutcome.ChangesRequested) with { CanResubmit = true });
        _reviews.Refusal = Refusal.ReviewStillPending;
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#resubmit-review").Click();

        Assert.Equal("The review is still waiting on its reviewers.", pane.Find("#task-review [role=alert]").TextContent);
    }

    [Fact]
    public void A_reviewed_tasks_checkbox_offers_only_the_statuses_set_by_hand()
    {
        UseLanguage("en");
        Reviewed(Review(ReviewOutcome.ChangesRequested));
        _tasks.Tasks[TASK] = _tasks.Tasks[TASK] with { Status = WorkStatus.InProgress };
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find($"#pane-check-{TASK}").Click();

        Assert.Empty(_tasks.Statuses);
        Assert.Equal(["To do", "In progress", "Awaiting decision", "Done", "Rejected"],
            pane.FindAll($"#pane-status-menu-{TASK} button").Select(button => button.TextContent.Trim()));
        pane.Find("#task-status").Click();
        Assert.Equal(5, pane.FindAll($"#picker-status-menu-{TASK} button").Count);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();

    private static string HeaderOf(IRenderedComponent<TaskPane> pane) => WhiteSpace().Replace(pane.Find("#task-review-status").TextContent, " ").Trim();

    private static WorkReviewView Review(ReviewOutcome outcome) =>
        new(new PersonSummary(8, "Mona Al-Saud", "mona@alnoor.example"), ApprovalRule.All, 0, 2, outcome, false,
            [StubReviewService.OMAR, StubReviewService.SARA], [StubReviewService.OMAR, StubReviewService.SARA],
            [new ReviewRoundView(1, SUBMITTED, [])], false, false);

    private void Reviewed(WorkReviewView review) => _tasks.Tasks[TASK] = _tasks.Tasks[TASK] with { Status = WorkStatus.InReview, Review = review };

    private IRenderedComponent<TaskPane> Show() => Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, TASK));
}
