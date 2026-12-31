using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.GitHub;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed partial class TaskReviewTests : LocalisedContextBase
{
    private const long TASK = 21;
    private const long DELIVERABLE = 5;

    private static readonly DateTimeOffset SUBMITTED = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private static readonly SignedInPerson SARA_READING = DefaultServerAnswers.ADMIN with { Id = DefaultServerAnswers.SARA.Id };

    public TaskReviewTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
    }

    [Theory]
    [InlineData("en", "Request approval", "Ask Reviewers to approve this by", "Approval rule", "All reviewers", "Any one reviewer", "A number of reviewers", "Approvals needed")]
    [InlineData("ar", "طلب الموافقة", "اطلب من المراجعون الموافقة على هذا في موعد أقصاه", "قاعدة الموافقة", "جميع المراجعين", "أي مراجع واحد", "عدد من المراجعين", "عدد الموافقات المطلوبة")]
    public void Request_approval_asks_for_reviewers_and_the_rule_with_no_default_reviewer(
        string code, string title, string sentence, string rule, string all, string any, string number, string needed)
    {
        UseLanguage(code);

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(title, pane.Find("#request-approval-open").TextContent.Trim());
        Assert.Empty(pane.FindAll("#request-approval-form"));
        pane.Find("#request-approval-open").Click();
        string label = pane.Find("#review-reviewers-0").GetAttribute("aria-label")!;
        Assert.StartsWith(sentence.Split(label)[0], pane.Find(".ask-sentence").TextContent.Trim(), StringComparison.Ordinal);
        Assert.Contains(sentence.Split(label)[1].Trim(), pane.Find(".ask-sentence").TextContent, StringComparison.Ordinal);
        Assert.Empty(pane.FindAll(".asked-party, #review-rule-0"));
        PickBoth(pane);
        Assert.Equal(rule, pane.Find("label:has(> #review-rule-0) > span").TextContent);
        Assert.Equal([all, any, number], pane.FindAll("#review-rule-0 option").Select(option => option.TextContent));
        Assert.Empty(pane.FindAll("#review-approvals-0"));
        pane.Find("#review-rule-0").Change("2");
        Assert.Equal(needed, pane.Find("label[for=review-approvals-0]").TextContent.Trim());
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void Request_approval_opens_on_the_reviewer_when_nobody_is_suggested()
    {
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#request-approval-open").Click();

        StubBrowserElements elements = (StubBrowserElements)Services.GetRequiredService<IBrowserElements>();
        pane.WaitForAssertion(() => Assert.Equal("review-reviewers-0", elements.Focused[^1]));
    }

    [Fact]
    public void Request_approval_sends_the_reviewers_picked_and_the_rule()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#request-approval-open").Click();
        PickBoth(pane);
        pane.Find("#review-rule-0").Change("2");
        pane.Find("#review-approvals-0").Change("1");
        pane.Find("#request-approval-form").Submit();

        RequestApprovalForm sent = Assert.Single(Server.Sent<IReviewService, RequestApprovalForm>(service => service.RequestApprovalAsync(default!, default)));
        DeliverableForm asked = Assert.Single(sent.Deliverables);
        Assert.Equal((TASK, ApprovalRule.AtLeast, 1), (sent.TaskId, asked.Rule, asked.ApprovalsAsked));
        Assert.Equal([DefaultServerAnswers.SARA.Id, DefaultServerAnswers.OMAR.Id], asked.ReviewerIds);
    }

    [Fact]
    public void A_request_with_nobody_picked_is_refused_beside_the_reviewers_before_anything_is_sent()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#request-approval-open").Click();
        pane.Find("#request-approval-form").Submit();

        Assert.Equal("Pick at least one reviewer.", pane.Find("#review-reviewers-0-refusal").TextContent);
        Assert.Empty(Server.CallsTo<IReviewService>(service => service.RequestApprovalAsync(default!, default)));
    }

    [Theory]
    [InlineData(false, WorkStatus.ToDo)]
    [InlineData(true, WorkStatus.Done)]
    public void Request_approval_is_not_offered_to_a_reader_or_on_a_closed_task(bool canEdit, WorkStatus status)
    {
        UseLanguage("en");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = canEdit, Status = status });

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
        Reviewed(Deliverable(ReviewOutcome.Pending) with { Approvals = 2, ApprovalsNeeded = 3, WaitingOn = [DefaultServerAnswers.SARA] });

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
            DefaultServerAnswers.SARA, DefaultServerAnswers.OMAR,
            .. Enumerable.Range(1, 11).Select(index => new PersonSummary(100 + index, $"Person {index}", string.Empty)),
        ];
        Reviewed(Deliverable(ReviewOutcome.Pending) with { Approvals = approvals, ApprovalsNeeded = 3, WaitingOn = people.Take(waiting).ToList() });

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
        Reviewed(Deliverable(outcome) with
        {
            IsOver = isOver,
            Approvals = 2,
            ApprovalsNeeded = 2,
            Rounds = [Round(1, new VerdictView(DefaultServerAnswers.SARA, verdict, "Darker", SUBMITTED))],
        });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(header, HeaderOf(pane));
    }

    [Theory]
    [InlineData("en", "1 of 3 approved · waiting on Sara Nasser (video), Omar Salem (code)", "Optional")]
    [InlineData("ar", "موافقة واحدة من 3 · بانتظار Sara Nasser (video)، Omar Salem (code)", "اختياري")]
    public void The_header_names_each_deliverable_waited_on_and_leaves_out_the_optional_ones(string code, string header, string optional)
    {
        UseLanguage(code);
        Reviewed(Review(
            Deliverable(ReviewOutcome.Pending) with { Name = "video", WaitingOn = [DefaultServerAnswers.SARA] },
            Deliverable(ReviewOutcome.Pending) with { Id = 6, Name = "code", WaitingOn = [DefaultServerAnswers.OMAR] },
            Deliverable(ReviewOutcome.Approved) with { Id = 7, Name = "notes", WaitingOn = [] },
            Deliverable(ReviewOutcome.Pending) with { Id = 8, Name = "poster", IsOptional = true }));

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(header, HeaderOf(pane));
        Assert.Equal(optional, pane.Find("#deliverable-8 .badge").TextContent);
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void The_header_still_names_who_is_waited_on_once_another_deliverable_is_sent_back()
    {
        UseLanguage("en");
        Reviewed(Review(
            Deliverable(ReviewOutcome.ChangesRequested) with { Name = "video", Rounds = [Round(1, new VerdictView(DefaultServerAnswers.SARA, Verdict.RequestChanges, "Darker", SUBMITTED))] },
            Deliverable(ReviewOutcome.Pending) with { Id = 6, Name = "code", WaitingOn = [DefaultServerAnswers.OMAR] }) with
        { Outcome = ReviewOutcome.ChangesRequested });

        Assert.Equal("Changes requested by Sara Nasser (video) · waiting on Omar Salem (code)", HeaderOf(Show()));
    }

    [Fact]
    public void Each_deliverable_is_answered_and_submitted_again_on_its_own()
    {
        UseLanguage("en");
        Reviewed(Review(
            Deliverable(ReviewOutcome.ChangesRequested) with { Name = "video", CanResubmit = true },
            Deliverable(ReviewOutcome.Pending) with { Id = 6, Name = "code", CanAnswer = true }));
        IRenderedComponent<TaskPane> pane = Show();

        Assert.Empty(pane.FindAll("#verdict-form-5, #resubmit-review-6"));
        pane.Find("#verdict-form-6").Submit();
        pane.Find("#resubmit-review-5").Click();

        Assert.Equal(6, Assert.Single(Server.Sent<IReviewService, VerdictForm>(service => service.GiveVerdictAsync(default!, default))).DeliverableId);
        Assert.Equal(DELIVERABLE, Assert.Single(Server.Sent<IReviewService, ResubmitForm>(service => service.ResubmitAsync(default!, default))).DeliverableId);
    }

    [Theory]
    [InlineData("en", "Add deliverable", "Deliverable name (optional)", "Optional: approval does not wait for it", "Remove deliverable", "Required", "Deliverable 1", "Deliverable 2")]
    [InlineData("ar", "إضافة مُخرَج", "اسم المُخرَج (اختياري)", "اختياري: الاعتماد لا ينتظره", "إزالة المُخرَج", "إلزامي", "المُخرَج 1", "المُخرَج 2")]
    public void A_request_takes_several_deliverables_and_keeps_the_required_reviewers_on_those_not_optional(
        string code, string add, string name, string optional, string remove, string required, string first, string second)
    {
        UseLanguage(code);
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.OMAR, DefaultServerAnswers.SARA], [DefaultServerAnswers.OMAR], [], [], []));
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#request-approval-open").Click();

        Assert.Empty(pane.FindAll("#review-optional-0, #remove-deliverable-0, #deliverables-hint"));
        Assert.Equal(required, pane.Find("#review-reviewers-0-asked .is-locked .text-muted").TextContent);
        Assert.Empty(pane.FindAll($"#review-reviewers-0-remove-{DefaultServerAnswers.OMAR.Id}"));
        Assert.Empty(pane.FindAll("#request-approval details"));
        Assert.Equal(add, pane.Find("#add-deliverable").TextContent.Trim());
        pane.Find("#add-deliverable").Click();

        Assert.NotEmpty(pane.FindAll("#deliverables-hint"));
        Assert.NotEmpty(pane.FindAll("#review-name-0"));
        Assert.Equal([first, second], pane.FindAll(".asked-part > .asked-part-band > h4").Select(title => title.TextContent));
        Assert.Equal("deliverable-fields-1-title", pane.Find("#deliverable-fields-1").GetAttribute("aria-labelledby"));
        Assert.Equal(name, pane.Find("label[for=review-name-1]").TextContent);
        Assert.Equal(optional, pane.Find("label:has(> #review-optional-1) > span").TextContent);
        Assert.Equal(remove, pane.Find("#remove-deliverable-1").TextContent.Trim());
        AssertFitsAPhone(pane);
        pane.Find("#review-name-0").Change("video");
        pane.Find("#review-name-1").Change("poster");
        pane.Find("#review-optional-1").Change(true);
        pane.Pick("review-reviewers-1", 1);
        pane.Find("#request-approval-form").Submit();

        IReadOnlyList<DeliverableForm> sent = Assert.Single(Server.Sent<IReviewService, RequestApprovalForm>(service => service.RequestApprovalAsync(default!, default))).Deliverables;
        Assert.Equal([("video", false), ("poster", true)], sent.Select(part => (part.Name, part.IsOptional)));
        Assert.Equal([DefaultServerAnswers.OMAR.Id], sent[0].ReviewerIds);
        Assert.Equal([DefaultServerAnswers.SARA.Id], sent[1].ReviewerIds);
    }

    [Theory]
    [InlineData("en", "Deliverable 1", "Deliverable 2", "File")]
    [InlineData("ar", "المُخرَج 1", "المُخرَج 2", "ملف")]
    public void A_deliverable_is_headed_by_its_name_or_its_kind_or_its_place(string code, string first, string second, string file)
    {
        UseLanguage(code);
        DeliverableView plain = Deliverable(ReviewOutcome.Pending);
        DeliverableView ofKind = plain with { Kind = new DeliverableKindSummary(3, string.Empty, DeliverableCarries.File, DeliverableIcon.File) };

        Assert.Equal([first], TitlesOf(plain));
        Assert.Equal([file], TitlesOf(ofKind));
        Assert.Equal(["video"], TitlesOf(ofKind with { Name = "video" }));
        Assert.Equal([first, second], TitlesOf(plain, plain with { Id = 6 }));
        Assert.Equal([file, "video", $"{file} 2", second.Replace('2', '4'), $"{file} 3"],
            TitlesOf(ofKind, ofKind with { Id = 6, Name = "video" }, ofKind with { Id = 7 }, plain with { Id = 8 }, ofKind with { Id = 9 }));

        IEnumerable<string> TitlesOf(params DeliverableView[] deliverables)
        {
            Reviewed(deliverables);
            IRenderedComponent<TaskPane> pane = Show();
            AssertFitsAPhone(pane);
            Assert.Equal(deliverables[0] is { Kind: not null, Name.Length: > 0 } ? 1 : 0, pane.FindAll($"#deliverable-kind-{DELIVERABLE}").Count);
            Assert.All(deliverables.Skip(1), own => Assert.Equal(own is { Kind: not null, Name.Length: > 0 } ? 1 : 0, pane.FindAll($"#deliverable-kind-{own.Id}").Count));
            return pane.FindAll(".deliverable-head > h4").Select(title => title.TextContent).ToList();
        }
    }

    [Theory]
    [InlineData("en", "Link")]
    [InlineData("ar", "رابط")]
    public void Two_links_without_a_name_are_told_apart_in_the_status_line_and_the_activity(string code, string link)
    {
        UseLanguage(code);
        DeliverableView first = Deliverable(ReviewOutcome.Pending) with { Kind = new DeliverableKindSummary(3, string.Empty, DeliverableCarries.Link, DeliverableIcon.Link), WaitingOn = [DefaultServerAnswers.SARA] };
        Reviewed(first, first with { Id = 6, WaitingOn = [DefaultServerAnswers.OMAR] });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal([link, $"{link} 2"], pane.FindAll("#review-pinned .font-semibold").Select(heading => heading.TextContent.Trim()));
        Assert.Equal([link, $"{link} 2"], pane.FindAll("#task-review [role=group][id^=deliverable-]").Select(group => pane.Find($"#{group.GetAttribute("aria-labelledby")}").TextContent));
        Assert.Contains($"({link} 2)", pane.Find("#task-status-line").TextContent, StringComparison.Ordinal);
        Assert.Single(pane.FindAll("#task-feed li"), entry => entry.TextContent.Contains($"{link} 2", StringComparison.Ordinal));

        Reviewed(first);
        Assert.Empty(Show().FindAll("#review-pinned .font-semibold"));
    }

    [Theory]
    [InlineData("en", "Reviews", "asked for review", "Approved an earlier round", "Required")]
    [InlineData("ar", "المراجعات", "طلب المراجعة", "وافق على جولة سابقة", "إلزامي")]
    public void The_activity_pins_where_the_review_stands_and_can_show_the_review_alone(string code, string filter, string asked, string earlier, string required)
    {
        UseLanguage(code);
        Reviewed(Deliverable(ReviewOutcome.Pending) with
        {
            Name = "video",
            Approvals = 1,
            Reviewers = [new ReviewerView(DefaultServerAnswers.SARA, Verdict.Approve, IsFromEarlierRound: true, IsRequired: true), new ReviewerView(DefaultServerAnswers.OMAR)],
            WaitingOn = [DefaultServerAnswers.OMAR],
            Rounds = [Round(1, new VerdictView(DefaultServerAnswers.SARA, Verdict.Approve, "Lovely", SUBMITTED)), Round(2)],
        });
        IRenderedComponent<TaskPane> pane = Show();

        string sara = pane.Find($"#reviewer-{DELIVERABLE}-{DefaultServerAnswers.SARA.Id}").TextContent;
        Assert.Contains(earlier, sara);
        Assert.Contains(required, sara);
        Assert.Contains("video", pane.Find("#review-pinned").TextContent);
        Assert.Contains("Omar Salem", pane.Find("#task-status-line").TextContent);
        Assert.DoesNotContain("Omar Salem", pane.Find("#review-pinned").TextContent);
        Assert.Equal(filter, pane.Find("#feed-mode-Reviews").GetAttribute("aria-label"));
        pane.Find("#feed-mode-Reviews").Change(true);

        IReadOnlyList<IElement> entries = pane.FindAll("#task-feed li");
        Assert.Equal(3, entries.Count);
        Assert.Contains(asked, entries[0].TextContent);
        Assert.Contains("Lovely", string.Concat(entries.Select(entry => entry.TextContent)));
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void A_review_an_agent_asked_for_names_it_on_the_words_and_in_the_activity(string code)
    {
        UseLanguage(code);
        ReviewRoundView round = Round(1);
        Reviewed(Deliverable(ReviewOutcome.Pending) with { IsPending = true, Rounds = [round with { IsByAgent = true, Note = "Look at the hand" }] });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Contains($"{round.Author.Name}[bot]", pane.Find(".round-words").TextContent, StringComparison.Ordinal);
        Assert.Contains($"{round.Author.Name}[bot]", pane.Find("#task-feed li").TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Answered by an agent")]
    [InlineData("ar", "أجاب عنه وكيل")]
    public void An_answer_an_agent_gave_is_marked_and_the_persons_own_is_not(string code, string mark)
    {
        UseLanguage(code);
        Reviewed(Deliverable(ReviewOutcome.ChangesRequested) with
        {
            Reviewers = [new ReviewerView(DefaultServerAnswers.OMAR, Verdict.Approve), new ReviewerView(DefaultServerAnswers.SARA, Verdict.RequestChanges) { IsByAgent = true }],
            Rounds = [Round(1, new VerdictView(DefaultServerAnswers.OMAR, Verdict.Approve, "Lovely", SUBMITTED), new VerdictView(DefaultServerAnswers.SARA, Verdict.Comment, "Looking", SUBMITTED, IsByAgent: true), new VerdictView(DefaultServerAnswers.SARA, Verdict.RequestChanges, "Darker", SUBMITTED, IsByAgent: true))],
        });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(mark, pane.Find($"#reviewer-bot-{DELIVERABLE}-{DefaultServerAnswers.SARA.Id}").GetAttribute("title"));
        Assert.Equal([true, false], pane.FindAll($"#reviewer-{DELIVERABLE}-{DefaultServerAnswers.SARA.Id} .verdict-words").Select(words => words.QuerySelector(".bot-mark") is not null));
        Assert.Empty(pane.FindAll($"#reviewer-{DELIVERABLE}-{DefaultServerAnswers.OMAR.Id} .bot-mark"));
        Assert.Contains("Sara Nasser[bot]", pane.Find("#review-pinned").TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void The_verdicts_of_someone_taken_off_the_review_are_marked_once_and_only_where_their_agent_gave_them(string code)
    {
        UseLanguage(code);
        Reviewed(Deliverable(ReviewOutcome.ChangesRequested) with
        {
            Reviewers = [new ReviewerView(DefaultServerAnswers.OMAR)],
            Rounds = [Round(1, new VerdictView(DefaultServerAnswers.SARA, Verdict.Comment, "Looking", SUBMITTED, IsByAgent: true), new VerdictView(DefaultServerAnswers.SARA, Verdict.RequestChanges, "Darker", SUBMITTED))],
        });

        IElement sara = Show().Find($"#reviewer-{DELIVERABLE}-{DefaultServerAnswers.SARA.Id}");

        Assert.Equal(DefaultServerAnswers.SARA.Name, sara.QuerySelector(".reviewer-name .font-medium")!.TextContent);
        Assert.Equal([true, false], sara.QuerySelectorAll(".verdict-words").Select(words => words.QuerySelector(".bot-mark") is not null));
        Assert.Single(sara.QuerySelectorAll(".bot-mark"));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void An_agents_Approve_with_words_is_marked_once_after_the_work_changed(string code)
    {
        UseLanguage(code);
        Reviewed(Deliverable(ReviewOutcome.Pending) with
        {
            Reviewers = [new ReviewerView(DefaultServerAnswers.SARA, IsApprovedBeforeChange: true) { IsByAgent = true }],
            Rounds = [Round(1, new VerdictView(DefaultServerAnswers.SARA, Verdict.Approve, "Lovely", SUBMITTED, IsStale: true, IsByAgent: true))],
        });

        IElement sara = Show().Find($"#reviewer-{DELIVERABLE}-{DefaultServerAnswers.SARA.Id}");

        Assert.Equal($"reviewer-bot-{DELIVERABLE}-{DefaultServerAnswers.SARA.Id}", Assert.Single(sara.QuerySelectorAll(".bot-mark")).Id);
    }

    [Theory]
    [InlineData("en", "Review", "Changes requested", "Waiting", "Round 1", "Rejected")]
    [InlineData("ar", "المراجعة", "طُلبت تعديلات", "بالانتظار", "الجولة 1", "مرفوض")]
    public void The_review_lists_each_reviewers_answer_and_the_activity_keeps_earlier_rounds(string code, string heading, string changes, string waiting, string round, string reject)
    {
        UseLanguage(code);
        Reviewed(Deliverable(ReviewOutcome.ChangesRequested) with
        {
            Rounds =
            [
                Round(1, new VerdictView(DefaultServerAnswers.OMAR, Verdict.Reject, "Start over", SUBMITTED)),
                Round(2, new VerdictView(DefaultServerAnswers.SARA, Verdict.RequestChanges, "Darker", SUBMITTED)),
            ],
        });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(heading, pane.Find("#task-review h3").TextContent.Trim());
        IElement sara = pane.Find($"#reviewer-{DELIVERABLE}-{DefaultServerAnswers.SARA.Id}");
        Assert.Equal(changes, sara.QuerySelector(".status-badge")!.TextContent.Trim());
        Assert.Contains("Darker", sara.TextContent);
        Assert.Equal(waiting, pane.Find($"#reviewer-{DELIVERABLE}-{DefaultServerAnswers.OMAR.Id} .status-badge").TextContent.Trim());
        IElement earlier = pane.FindAll("#task-feed li").Single(entry => entry.TextContent.Contains("Start over"));
        Assert.Contains(round, WhiteSpace().Replace(earlier.TextContent, " "));
        Assert.Equal(reject, earlier.QuerySelector(".status-badge")!.TextContent.Trim());
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Approve", "Request changes", "Reject", "Comment only", "A comment says why.")]
    [InlineData("ar", "موافقة", "طلب تعديلات", "رفض", "تعليق فقط", "اكتب تعليقًا يوضّح السبب.")]
    public void A_reviewer_sends_a_verdict_with_one_button_and_an_objection_needs_a_comment(
        string code, string approve, string changes, string reject, string comment, string missing)
    {
        UseLanguage(code);
        Reviewed(Deliverable(ReviewOutcome.Pending) with { CanAnswer = true });
        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal([approve, changes, reject, comment], pane.FindAll("#verdict-form-5 button").Select(button => button.TextContent.Trim()));
        Assert.Empty(pane.FindAll("#verdict-comment-5"));
        pane.Find($"#verdict-{DELIVERABLE}-RequestChanges").Click();
        Assert.Equal([changes], pane.FindAll("#verdict-form-5 button[type=submit]").Select(button => button.TextContent.Trim()));
        AssertFitsAPhone(pane);
        pane.Find($"#verdict-{DELIVERABLE}-RequestChanges").Click();
        Assert.Equal(missing, pane.Find("#verdict-comment-5-refusal").TextContent);
        Assert.Empty(Server.CallsTo<IReviewService>(service => service.GiveVerdictAsync(default!, default)));
        pane.Find("#verdict-comment-5").Input("Darker");
        pane.Find($"#verdict-{DELIVERABLE}-RequestChanges").Click();

        VerdictForm sent = Assert.Single(Server.Sent<IReviewService, VerdictForm>(service => service.GiveVerdictAsync(default!, default)));
        Assert.Equal((TASK, DELIVERABLE, 1, Verdict.RequestChanges, "Darker"), (sent.TaskId, sent.DeliverableId, sent.Round, sent.Verdict, sent.Comment));
    }

    [Fact]
    public void Approve_needs_no_comment_and_only_a_reviewer_still_waited_on_is_asked()
    {
        UseLanguage("en");
        Reviewed(Deliverable(ReviewOutcome.Pending) with { CanAnswer = true });
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#verdict-form-5").Submit();

        Assert.Equal(Verdict.Approve, Assert.Single(Server.Sent<IReviewService, VerdictForm>(service => service.GiveVerdictAsync(default!, default))).Verdict);
        Reviewed(Deliverable(ReviewOutcome.Pending));
        Assert.Empty(Show().FindAll("#verdict-form-5"));
    }

    [Theory]
    [InlineData("en", "Change verdict", "Approve", "Reject", "Comment only", "Cancel", "“Comment only” takes your verdict back, and the review waits for you again.")]
    [InlineData("ar", "تغيير القرار", "موافقة", "رفض", "تعليق فقط", "إلغاء", "خيار «تعليق فقط» يسحب قرارك، فتعود المراجعة إلى انتظارك.")]
    public void A_reviewer_changes_their_verdict_to_any_other_one(string code, string change, string approve, string reject, string comment, string cancel, string hint)
    {
        UseLanguage(code);
        Reviewed(AnsweredBySara());
        IRenderedComponent<TaskPane> pane = Show(SARA_READING);
        Assert.Empty(pane.FindAll("#verdict-form-5"));

        Assert.Equal(change, pane.Find("#change-verdict-5").TextContent.Trim());
        pane.Find("#change-verdict-5").Click();

        Assert.Equal([approve, reject, comment, cancel], pane.FindAll("#verdict-form-5 button").Select(button => button.TextContent.Trim()));
        Assert.Contains(hint, pane.Find("#verdict-form-5").TextContent, StringComparison.Ordinal);
        Assert.Empty(pane.FindAll("#change-verdict-5"));
        AssertFitsAPhone(pane);

        pane.Find($"#verdict-{DELIVERABLE}-Approve").Click();

        VerdictForm sent = Assert.Single(Server.Sent<IReviewService, VerdictForm>(service => service.GiveVerdictAsync(default!, default)));
        Assert.Equal((Verdict.Approve, true, 1), (sent.Verdict, sent.IsChange, sent.Round));
    }

    [Fact]
    public void A_reviewer_takes_their_verdict_back_with_a_comment()
    {
        UseLanguage("en");
        Reviewed(AnsweredBySara());
        IRenderedComponent<TaskPane> pane = Show(SARA_READING);
        pane.Find("#change-verdict-5").Click();
        pane.Find($"#verdict-{DELIVERABLE}-Comment").Click();
        pane.Find("#verdict-comment-5").Input("I looked at the wrong file");

        pane.Find($"#verdict-{DELIVERABLE}-Comment").Click();

        VerdictForm sent = Assert.Single(Server.Sent<IReviewService, VerdictForm>(service => service.GiveVerdictAsync(default!, default)));
        Assert.Equal((Verdict.Comment, true, "I looked at the wrong file"), (sent.Verdict, sent.IsChange, sent.Comment));
    }

    [Fact]
    public void Cancel_leaves_the_verdict_as_it_is()
    {
        UseLanguage("en");
        Reviewed(AnsweredBySara());
        IRenderedComponent<TaskPane> pane = Show(SARA_READING);
        pane.Find("#change-verdict-5").Click();

        pane.Find($"#verdict-{DELIVERABLE}-cancel").Click();

        StubBrowserElements elements = (StubBrowserElements)Services.GetRequiredService<IBrowserElements>();
        pane.WaitForAssertion(() => Assert.Equal([$"verdict-{DELIVERABLE}-Approve", "change-verdict-5"], elements.FocusedIfLost.TakeLast(2)));
        Assert.Empty(pane.FindAll("#verdict-form-5"));
        Assert.Single(pane.FindAll("#change-verdict-5"));
        Assert.Empty(Server.CallsTo<IReviewService>(service => service.GiveVerdictAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", "Change verdict on ⁨Code⁩", "Change verdict on ⁨Video⁩")]
    [InlineData("ar", "تغيير القرار بشأن ⁨Code⁩", "تغيير القرار بشأن ⁨Video⁩")]
    public void With_several_deliverables_each_change_names_what_it_is_about(string code, string first, string second)
    {
        UseLanguage(code);
        Reviewed(AnsweredBySara() with { Name = "Code" }, AnsweredBySara() with { Id = 6, Name = "Video" });

        IRenderedComponent<TaskPane> pane = Show(SARA_READING);

        Assert.Equal([first, second], new[] { "#change-verdict-5", "#change-verdict-6" }.Select(id => pane.Find(id).GetAttribute("aria-label")));
    }

    [Fact]
    public void A_verdict_that_is_too_late_to_change_offers_no_change()
    {
        UseLanguage("en");
        Reviewed(AnsweredBySara() with { CanChangeVerdict = false });

        Assert.Empty(Show(SARA_READING).FindAll("#change-verdict-5"));
    }

    [Theory]
    [InlineData("en", Verdict.Approve, "changed their verdict", "Approved")]
    [InlineData("en", Verdict.Comment, "took back their verdict", "Commented")]
    [InlineData("ar", Verdict.Approve, "تغيير القرار", "تمت الموافقة")]
    [InlineData("ar", Verdict.Comment, "سحب القرار", "تم التعليق")]
    public void The_task_shows_the_new_verdict_and_the_activity_keeps_both(string code, Verdict second, string words, string badge)
    {
        UseLanguage(code);
        Reviewed(AnsweredBySara() with
        {
            Rounds = [Round(1,
                new VerdictView(DefaultServerAnswers.SARA, Verdict.RequestChanges, "Darker", SUBMITTED) { IsReplaced = true },
                new VerdictView(DefaultServerAnswers.SARA, second, "Fine after all", SUBMITTED.AddHours(1)) { IsChange = true })],
        });

        IRenderedComponent<TaskPane> pane = Show();

        IElement sara = pane.Find($"#reviewer-{DELIVERABLE}-{DefaultServerAnswers.SARA.Id}");
        Assert.DoesNotContain("Darker", sara.TextContent, StringComparison.Ordinal);
        Assert.Contains("Fine after all", sara.TextContent, StringComparison.Ordinal);
        Assert.Single(pane.FindAll("#task-feed li"), entry => entry.TextContent.Contains("Darker", StringComparison.Ordinal) && !entry.TextContent.Contains(words, StringComparison.Ordinal));
        IElement changed = Assert.Single(pane.FindAll("#task-feed li"), entry => entry.TextContent.Contains("Fine after all", StringComparison.Ordinal));
        Assert.Contains(words, changed.TextContent, StringComparison.Ordinal);
        Assert.Equal(badge, changed.QuerySelector(".status-badge")!.TextContent.Trim());
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void A_lone_reviewer_sees_the_form_without_a_row_saying_they_are_waited_on()
    {
        UseLanguage("en");
        DeliverableView alone = Deliverable(ReviewOutcome.Pending) with { Reviewers = [new ReviewerView(DefaultServerAnswers.SARA)], WaitingOn = [DefaultServerAnswers.SARA], CanAnswer = true };
        SignedInPerson sara = DefaultServerAnswers.ADMIN with { Id = DefaultServerAnswers.SARA.Id };
        Reviewed(alone);

        IRenderedComponent<TaskPane> own = Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, TASK).AddCascadingValue(sara));

        Assert.Empty(own.FindAll($"#reviewer-{DELIVERABLE}-{DefaultServerAnswers.SARA.Id}"));
        Assert.Single(own.FindAll($"#verdict-form-{DELIVERABLE}"));
        Reviewed(alone with { CanAnswer = false });
        Assert.Single(Show().FindAll($"#reviewer-{DELIVERABLE}-{DefaultServerAnswers.SARA.Id}"));
    }

    [Theory]
    [InlineData("en", "Round 1")]
    [InlineData("ar", "الجولة 1")]
    public void The_activity_leaves_out_the_round_of_a_deliverable_that_has_one_and_the_status_its_steps_give(string code, string round)
    {
        UseLanguage(code);
        ActivityView submitted = DefaultServerAnswers.ACTIVITY[0] with { Kind = ActivityKind.StatusChanged, From = nameof(WorkStatus.InProgress), To = nameof(WorkStatus.InReview) };
        Server.AnswerActivity([submitted, submitted with { From = nameof(WorkStatus.ToDo), To = nameof(WorkStatus.InProgress) }]);
        Server.Answer<ICommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default), []);
        Reviewed(Deliverable(ReviewOutcome.Pending));

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Single(pane.FindAll("#task-feed li.feed-change"));
        Assert.DoesNotContain(round, pane.Find("#task-feed").TextContent, StringComparison.Ordinal);
        pane.Find("#feed-mode-All").Change(true);
        Assert.Equal(2, pane.FindAll("#task-feed li.feed-change").Count);
    }

    [Theory]
    [InlineData("en", "Request approval again")]
    [InlineData("ar", "طلب الموافقة من جديد")]
    public void Whoever_may_resubmit_asks_the_same_reviewers_again(string code, string text)
    {
        UseLanguage(code);
        Reviewed(Deliverable(ReviewOutcome.ChangesRequested) with { CanResubmit = true });
        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(text, pane.Find("#resubmit-review-5").TextContent.Trim());
        pane.Find("#resubmit-review-5").Click();

        ResubmitForm sent = Assert.Single(Server.Sent<IReviewService, ResubmitForm>(service => service.ResubmitAsync(default!, default)));
        Assert.Equal((TASK, DELIVERABLE), (sent.TaskId, sent.DeliverableId));
    }

    [Fact]
    public void Approved_work_asks_again_only_once_its_button_opens_the_form()
    {
        UseLanguage("en");
        Reviewed(Deliverable(ReviewOutcome.Approved) with { CanResubmit = true });
        IRenderedComponent<TaskPane> pane = Show();

        Assert.Empty(pane.FindAll("#resubmit-note-5"));
        pane.Find("#resubmit-review-dialog-5-open").Click();
        pane.Find("#resubmit-note-5").Change("New card logos");
        pane.Find("#resubmit-review-dialog-5-form").Submit();

        Assert.Equal("New card logos", Assert.Single(Server.Sent<IReviewService, ResubmitForm>(service => service.ResubmitAsync(default!, default))).Note);
    }

    [Fact]
    public void What_changed_goes_with_the_next_round_and_shows_at_once()
    {
        UseLanguage("en");
        Reviewed(Deliverable(ReviewOutcome.ChangesRequested) with { CanResubmit = true });
        TaskCompletionSource<object?> asking = Server.Hold<IReviewService>(service => service.ResubmitAsync(default!, default));
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#resubmit-note-5").Change("The refund window is in now");
        pane.Find("#ask-again-5").Submit();

        Assert.Equal("The refund window is in now", Assert.Single(Server.Sent<IReviewService, ResubmitForm>(service => service.ResubmitAsync(default!, default))).Note);
        Assert.Contains("The refund window is in now", pane.Find("#round-words-5").TextContent, StringComparison.Ordinal);

        asking.SetException(new RefusedException(Refusal.ReviewStillPending));

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("#round-words-5")));
        Assert.Equal("The refund window is in now", pane.Find("#resubmit-note-5").GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", "Asked for in round 1")]
    [InlineData("ar", "المطلوب في الجولة 1")]
    public void A_later_round_shows_its_note_and_what_was_asked_for_in_the_one_before(string code, string heading)
    {
        UseLanguage(code);
        DeliverableView sentBack = Deliverable(ReviewOutcome.Pending);
        ReviewRoundView first = sentBack.Rounds[^1];
        VerdictView objection = new(DefaultServerAnswers.SARA, Verdict.RequestChanges, "<p>Add the refund window</p>", first.SubmittedAt);
        ReviewRoundView before = first with { Verdicts = [objection] };
        Reviewed(sentBack with { CanAnswer = true, IsPending = true, Rounds = [before, before.Again(first.Author, first.SubmittedAt).Noting("It is in now")] });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal("It is in now", pane.Find("#round-words-5 .round-note").TextContent.Trim());
        Assert.Equal(heading, pane.Find("#round-words-5-before h5").TextContent);
        Assert.Contains("Add the refund window", pane.Find("#round-words-5-before").TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Edit request", "Save request", "Cancel request")]
    [InlineData("ar", "تعديل الطلب", "حفظ الطلب", "إلغاء الطلب")]
    public void A_request_is_edited_from_how_it_stands_or_cancelled(string code, string edit, string save, string cancel)
    {
        UseLanguage(code);
        Reviewed(Review(Deliverable(ReviewOutcome.Pending) with { Reviewers = [new ReviewerView(DefaultServerAnswers.SARA)], Rule = ApprovalRule.AtLeast, ApprovalsAsked = 1 }) with { CanChange = true, CanCancel = true });
        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(edit, pane.Find("#change-review-open").TextContent.Trim());
        pane.Find("#change-review-open").Click();
        Assert.Equal(save, pane.Find("#change-review-form button[type=submit]").TextContent.Trim());
        Assert.Equal(cancel, pane.Find("#cancel-review").TextContent.Trim());
        Assert.Equal("1", pane.Find("#review-approvals-0").GetAttribute("value"));
        AssertFitsAPhone(pane);
        pane.Pick("review-reviewers-0", 0);
        pane.Find("#review-rule-0").Change("0");
        pane.Find("#change-review-form").Submit();

        RequestApprovalForm sent = Assert.Single(Server.Sent<IReviewService, RequestApprovalForm>(service => service.ChangeRequestAsync(default!, default)));
        DeliverableForm asked = Assert.Single(sent.Deliverables);
        Assert.Equal((TASK, DELIVERABLE, ApprovalRule.All), (sent.TaskId, asked.Id, asked.Rule));
        Assert.Equal([DefaultServerAnswers.OMAR.Id], asked.ReviewerIds);
        pane.Find("#cancel-review-confirm").Click();
        Assert.Equal([TASK], Server.Sent<IReviewService, long>(service => service.CancelRequestAsync(0, default)));
    }

    [Theory]
    [InlineData("en", "Pick today or a later day.")]
    [InlineData("ar", "اختر اليوم أو يومًا بعده.")]
    public async Task A_request_being_edited_keeps_its_past_date_and_takes_no_other(string code, string refused)
    {
        UseLanguage(code);
        DateOnly standing = new(2020, 1, 6);
        Reviewed(Review(Deliverable(ReviewOutcome.Pending) with { DueDate = standing }) with { CanChange = true });
        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#change-review-open").Click();

        await pane.PickDateAsync("review-due-0", standing.AddDays(1));
        Assert.Equal(refused, pane.Find("#review-due-0-refusal").TextContent);
        pane.Find("#change-review-form").Submit();
        Assert.Empty(Server.CallsTo<IReviewService>(service => service.ChangeRequestAsync(default!, default)));

        await pane.PickDateAsync("review-due-0", standing);
        Assert.Empty(pane.FindAll("#review-due-0-refusal"));
        pane.Find("#change-review-form").Submit();
        RequestApprovalForm sent = Assert.Single(Server.Sent<IReviewService, RequestApprovalForm>(service => service.ChangeRequestAsync(default!, default)));
        Assert.Equal(standing, Assert.Single(sent.Deliverables).DueDate);
    }

    [Theory]
    [InlineData("en", "Cancel the approval request?", "Omar Salem, Sara Nasser will no longer be asked to review this. You cannot undo this: to get approval, you have to ask again.", "Keep request", "Someone cancelled the approval request.")]
    [InlineData("ar", "إلغاء طلب الموافقة؟", "لن يُطلب من Omar Salem، Sara Nasser مراجعة هذا بعد الآن. لا يمكنك التراجع عن ذلك: للحصول على الموافقة عليك أن تطلبها من جديد.", "إبقاء الطلب", "ألغى Someone طلب الموافقة.")]
    public void Cancelling_asks_first_and_names_who_is_no_longer_asked(string code, string title, string words, string keep, string cancelled)
    {
        UseLanguage(code);
        Reviewed(Review(Deliverable(ReviewOutcome.Pending) with { IsPending = true }) with { CanCancel = true });
        IRenderedComponent<TaskPane> pane = Show(new SignedInPerson(3, "Someone", false, true));

        pane.Find("#cancel-review").Click();

        Assert.Empty(Server.CallsTo<IReviewService>(service => service.CancelRequestAsync(0, default)));
        Assert.Contains("is-set-apart", pane.Find("#cancel-review").ClassList);
        string dialog = PlainText(pane.Find("#cancel-review-dialog"));
        Assert.All([title, words, keep], part => Assert.Contains(part, dialog, StringComparison.Ordinal));
        AssertFitsAPhone(pane);

        Server.Hold<IReviewService>(service => service.CancelRequestAsync(0, default));
        pane.Find("#cancel-review-confirm").Click();
        Assert.Equal([TASK], Server.Sent<IReviewService, long>(service => service.CancelRequestAsync(0, default)));
        Assert.Equal(cancelled, PlainText(pane.Find("#review-cancelled-by")));
    }

    [Fact]
    public void Only_those_the_round_still_waits_on_are_marked_as_waiting()
    {
        UseLanguage("en");
        Reviewed(Deliverable(ReviewOutcome.Pending) with { IsPending = true, WaitingOn = [DefaultServerAnswers.OMAR] });
        Assert.Single(Show().FindAll(".reviewer-answer .status-badge"));

        Reviewed(Deliverable(ReviewOutcome.ChangesRequested) with { WaitingOn = [] });
        Assert.Empty(Show().FindAll(".reviewer-answer .status-badge"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_late_pull_request_GitHub_decides_shows_that_beside_its_Due_date_and_not_on_its_card(string code)
    {
        UseLanguage(code);
        PullRequestView pull = new("https://github.example/a/b/pull/3", "a/b", 3, "Rig", PullRequestState.Open, false, "omar-dev", DateTimeOffset.UnixEpoch, null, "rig", "main", new PullRequestSize(1, 2, 3), false, false,
            IsDeciding: true, ["octo"], ReviewDecision.ReviewRequired, [], DateTimeOffset.UnixEpoch);
        Reviewed(Deliverable(ReviewOutcome.Pending) with { IsPending = true, IsLate = true, DueDate = new DateOnly(2026, 12, 1), Reviewers = [], WaitingOn = [], ApprovalsNeeded = 0, PullRequest = pull });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.EndsWith(code == "ar" ? "· متأخرة" : "· Late", PlainText(pane.Find($"#deliverable-due-{DELIVERABLE}.is-late")), StringComparison.Ordinal);
        Assert.Empty(pane.FindAll($"#pull-request-{DELIVERABLE} :is(.badge-error, .late-note)"));
        Assert.Empty(pane.FindAll($"#deliverable-unasked-{DELIVERABLE}"));
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", ApprovalRule.AnyOne, "Still needs Sara Nasser · waiting on Omar Salem")]
    [InlineData("ar", ApprovalRule.AnyOne, "ما زالت تلزم موافقة Sara Nasser · بانتظار Omar Salem")]
    [InlineData("en", ApprovalRule.All, "0 of 2 approved · Still needs Sara Nasser · waiting on Omar Salem")]
    public void The_header_names_the_Required_reviewer_who_has_not_answered(string code, ApprovalRule rule, string header)
    {
        UseLanguage(code);
        Reviewed(Deliverable(ReviewOutcome.Pending) with
        {
            IsPending = true,
            Rule = rule,
            Reviewers = [new ReviewerView(DefaultServerAnswers.OMAR), new ReviewerView(DefaultServerAnswers.SARA, IsRequired: true)],
        });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(header, HeaderOf(pane));
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Required reviewers must always approve.")]
    [InlineData("ar", "موافقة المراجعين الإلزاميين لازمة دائمًا.")]
    public void The_rule_says_that_Required_reviewers_must_always_approve(string code, string hint)
    {
        UseLanguage(code);
        ReviewRequestOptions options = new([DefaultServerAnswers.SARA, DefaultServerAnswers.OMAR], [DefaultServerAnswers.SARA], [], [], []);
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default), options);
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#request-approval-open").Click();
        pane.Pick("review-reviewers-0-add", 0);

        Assert.Equal(hint, pane.Find("#review-rule-hint-0").TextContent.Trim());
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Sara Nasser declined to review: Out of office", "Ask someone else")]
    [InlineData("ar", "اعتذر Sara Nasser عن المراجعة: Out of office", "اطلب من شخص آخر")]
    public void Once_the_last_reviewer_declined_it_says_who_and_why_and_offers_to_ask_someone_else(string code, string words, string ask)
    {
        UseLanguage(code);
        DeliverableView declined = Deliverable(ReviewOutcome.Pending) with { IsPending = true, Reviewers = [], WaitingOn = [], ApprovalsNeeded = 0, Declines = [ReviewDeclineView.By(DefaultServerAnswers.SARA, "Out of office")] };
        Reviewed(Review(declined) with { CanChange = true });

        IRenderedComponent<TaskPane> pane = Show(new SignedInPerson(8, "Mona Al-Saud", false, true));

        Assert.Equal(words, PlainText(pane.Find($"#review-decline-{DELIVERABLE}-{DefaultServerAnswers.SARA.Id}")));
        Assert.Equal(ask, pane.Find("#change-review-open.btn-primary").TextContent.Trim());
        Assert.Single(pane.FindAll("#task-move.is-yours"));
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void Editing_and_cancelling_are_not_offered_to_a_reader_and_a_removed_reviewers_words_stay()
    {
        UseLanguage("en");
        Reviewed(Deliverable(ReviewOutcome.Pending) with
        {
            Reviewers = [new ReviewerView(DefaultServerAnswers.OMAR)],
            WaitingOn = [DefaultServerAnswers.OMAR],
            Rounds = [Round(1, new VerdictView(DefaultServerAnswers.SARA, Verdict.Comment, "Looking", SUBMITTED))],
        });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Empty(pane.FindAll("#change-review-open, #cancel-review"));
        Assert.Contains("Looking", pane.Find($"#reviewer-{DELIVERABLE}-{DefaultServerAnswers.SARA.Id}").TextContent);
        Assert.Empty(pane.FindAll($"#reviewer-{DELIVERABLE}-{DefaultServerAnswers.SARA.Id} .status-badge"));
    }

    [Fact]
    public void What_the_server_refuses_a_resubmission_for_shows_by_the_review()
    {
        UseLanguage("en");
        Reviewed(Deliverable(ReviewOutcome.ChangesRequested) with { CanResubmit = true });
        Server.Refuse<IReviewService>(service => service.ResubmitAsync(default!, default), Refusal.ReviewStillPending);
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#resubmit-review-5").Click();

        Assert.Equal("The review is still waiting on its reviewers.", pane.Find("#task-review [role=alert]").TextContent);
    }

    [Fact]
    public void A_reviewed_task_offers_no_way_to_set_its_status_by_hand()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Status = WorkStatus.InProgress, Review = Review(Deliverable(ReviewOutcome.ChangesRequested)), CompletionRefusal = Refusal.ReviewOrDecisionOpen });
        IRenderedComponent<TaskPane> pane = Show();

        Assert.Empty(pane.FindAll("#pane-complete"));
        Assert.Empty(pane.FindAll("#start-task, #stop-task, #task-status"));
        Assert.Contains("In progress", pane.Find("#task-status-line").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Waiting for", "Route", "Hand", "Decline")]
    [InlineData("ar", "بانتظار توجيه", "توجيه", "تحويل", "اعتذار")]
    public void Route_hand_and_decline_actions_render_for_their_actors_in_both_languages(
        string language,
        string waitingText,
        string routeText,
        string handText,
        string declineText)
    {
        UseLanguage(language);
        TeamSummary design = new(3, "Design", null, TeamRights.NONE);
        Server.Answer<IReviewService, IReadOnlyList<PersonSummary>>(service => service.GetRouteCandidatesAsync(0, 0, default), [DefaultServerAnswers.OMAR]);
        Server.Answer<IReviewService, IReadOnlyList<PersonSummary>>(service => service.GetHandCandidatesAsync(0, 0, default), [DefaultServerAnswers.SARA]);
        Reviewed(Deliverable(ReviewOutcome.Pending) with
        {
            Team = design,
            CanRoute = true,
            CanHand = true,
            CanDecline = true,
        });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Contains(waitingText, pane.Find($"#deliverable-team-{DELIVERABLE}").TextContent, StringComparison.Ordinal);
        Assert.Contains(routeText, pane.Find($"#route-review-{DELIVERABLE}").TextContent, StringComparison.Ordinal);
        Assert.Contains(handText, pane.Find($"#hand-review-{DELIVERABLE}").TextContent, StringComparison.Ordinal);
        Assert.Contains(declineText, pane.Find($"#decline-review-{DELIVERABLE}-open").TextContent, StringComparison.Ordinal);

        pane.Pick($"route-review-{DELIVERABLE}", 0);
        Assert.Single(Server.Sent<IReviewService, RouteDeliverableForm>(service => service.RouteDeliverableAsync(default!, default)));
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();

    /// <summary>Asks Sara, then Omar too, in the form that is open.</summary>
    private static void PickBoth(IRenderedComponent<TaskPane> pane)
    {
        pane.Pick("review-reviewers-0", 1);
        pane.Pick("review-reviewers-0-add", 0);
    }

    private static string HeaderOf(IRenderedComponent<TaskPane> pane) => PlainText(pane.Find("#task-review-status"));

    /// <summary>The words of <paramref name="element" /> on one line, without the marks that set names apart.</summary>
    private static string PlainText(IElement element) => WhiteSpace().Replace(element.TextContent.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty), " ").Trim();

    private static ReviewRoundView Round(int number, params VerdictView[] verdicts) =>
        new(number, new PersonSummary(8, "Mona Al-Saud", "mona@alnoor.example"), SUBMITTED, verdicts);

    private static DeliverableView Deliverable(ReviewOutcome outcome) =>
        new(DELIVERABLE, string.Empty, false, ApprovalRule.All, outcome, false, 0, 2,
            [new ReviewerView(DefaultServerAnswers.OMAR), new ReviewerView(DefaultServerAnswers.SARA)], [DefaultServerAnswers.OMAR, DefaultServerAnswers.SARA], [Round(1)]);

    /// <summary>A deliverable Sara sent back and may still change their verdict on.</summary>
    private static DeliverableView AnsweredBySara() => Deliverable(ReviewOutcome.ChangesRequested) with
    {
        Reviewers = [new ReviewerView(DefaultServerAnswers.OMAR), new ReviewerView(DefaultServerAnswers.SARA) { Standing = Verdict.RequestChanges }],
        WaitingOn = [DefaultServerAnswers.OMAR],
        Rounds = [Round(1, new VerdictView(DefaultServerAnswers.SARA, Verdict.RequestChanges, "Darker", SUBMITTED))],
        CanChangeVerdict = true,
    };

    /// <summary>A review of the deliverables, coming to what the first one comes to.</summary>
    private static WorkReviewView Review(params DeliverableView[] deliverables) =>
        new(deliverables[0].Outcome, deliverables[0].IsOver && deliverables[0].Outcome == ReviewOutcome.Pending, deliverables);

    private void Reviewed(params DeliverableView[] deliverables) => Reviewed(Review(deliverables));

    private void Reviewed(WorkReviewView review) =>
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Status = WorkStatus.InReview, Review = review });

    private IRenderedComponent<TaskPane> Show(SignedInPerson? reader = null) => Render<TaskPane>(parameters =>
    {
        parameters.Add(pane => pane.TaskId, TASK);
        if (reader is not null)
            parameters.AddCascadingValue(reader);
    });
}
