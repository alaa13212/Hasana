using Hasana.Domain.Inbox;

namespace Hasana.Domain.Tests;

/// <summary>Which earlier Inbox items a notice that Hasana repeats takes the place of.</summary>
public sealed class NoticeSuccessionTests
{
    private const long PROJECT = 3;
    private const long GOAL = 4;
    private const long TASK = 5;
    private const long RECIPIENT = 6;
    private const long RULE = 7;

    [Theory]
    [InlineData(NoticeKind.StatusUpdateDue, NoticeKind.StatusUpdateDue)]
    [InlineData(NoticeKind.StatusUpdateDue, NoticeKind.OwedStatusLate)]
    [InlineData(NoticeKind.OwedStatusLate, NoticeKind.StatusUpdateDue)]
    [InlineData(NoticeKind.StatusLate, NoticeKind.StatusLate)]
    [InlineData(NoticeKind.PastTargetFinish, NoticeKind.PastTargetFinish)]
    [InlineData(NoticeKind.MilestoneLate, NoticeKind.MilestoneLate)]
    [InlineData(NoticeKind.ReviewDueSoon, NoticeKind.ReviewLate)]
    [InlineData(NoticeKind.ReviewLate, NoticeKind.ReviewDueSoon)]
    [InlineData(NoticeKind.TeamDecisionDueSoon, NoticeKind.TeamDecisionLate)]
    [InlineData(NoticeKind.GoalStatusUpdateDue, NoticeKind.GoalPeriodEndingWithUpdateDue)]
    [InlineData(NoticeKind.GoalPeriodEnding, NoticeKind.GoalPeriodEndingWithUpdateDue)]
    [InlineData(NoticeKind.TaskDue, NoticeKind.TaskLate)]
    [InlineData(NoticeKind.TaskLate, NoticeKind.TaskDue)]
    [InlineData(NoticeKind.TaskCommented, NoticeKind.TaskCommented)]
    [InlineData(NoticeKind.ReviewRequested, NoticeKind.ReviewFilesChanged)]
    [InlineData(NoticeKind.ReviewFilesChanged, NoticeKind.ReviewFilesChanged)]
    [InlineData(NoticeKind.ExpectedDeliverablesChanged, NoticeKind.ExpectedDeliverablesChanged)]
    [InlineData(NoticeKind.ExpectedDeliverablesHandedOver, NoticeKind.ExpectedDeliverablesHandedOver)]
    [InlineData(NoticeKind.RuleSkipsAction, NoticeKind.RuleSkipsAction)]
    [InlineData(NoticeKind.RuleSkipsAction, NoticeKind.RuleStopped)]
    [InlineData(NoticeKind.RuleStopped, NoticeKind.RuleSkipsAction)]
    public void A_later_word_about_the_same_thing_takes_the_place_of_the_earlier(NoticeKind earlier, NoticeKind later) =>
        Assert.True(NoticeSuccession.IsReplacedBy(ItemOf(earlier), ItemOf(later)));

    [Theory]
    [InlineData(NoticeKind.ReviewRequested, NoticeKind.ReviewLate)]
    [InlineData(NoticeKind.DecisionRequested, NoticeKind.DecisionDueSoon)]
    [InlineData(NoticeKind.ReviewFilesChanged, NoticeKind.ReviewRequested)]
    [InlineData(NoticeKind.ReviewLateForAuthor, NoticeKind.ReviewLate)]
    [InlineData(NoticeKind.GoalPeriodEndingWithUpdateDue, NoticeKind.GoalStatusUpdateDue)]
    [InlineData(NoticeKind.GoalPeriodEndingWithUpdateDue, NoticeKind.GoalPeriodEnding)]
    [InlineData(NoticeKind.GoalPeriodEnding, NoticeKind.GoalStatusUpdateDue)]
    [InlineData(NoticeKind.PastTargetFinish, NoticeKind.StatusLate)]
    [InlineData(NoticeKind.MentionedYou, NoticeKind.MentionedYou)]
    [InlineData(NoticeKind.TaskCommented, NoticeKind.MentionedYou)]
    [InlineData(NoticeKind.ExpectedDeliverableNotNeeded, NoticeKind.ExpectedDeliverableNotNeeded)]
    [InlineData(NoticeKind.ExpectedFileInfected, NoticeKind.ExpectedFileInfected)]
    public void What_asks_for_something_else_or_more_stays(NoticeKind earlier, NoticeKind later) =>
        Assert.False(NoticeSuccession.IsReplacedBy(ItemOf(earlier), ItemOf(later)));

    [Fact]
    public void An_item_about_another_task_project_goal_Rule_or_person_stays()
    {
        InboxItem status = ItemOf(NoticeKind.StatusLate);
        status.ProjectId = PROJECT + 1;
        InboxItem goal = ItemOf(NoticeKind.GoalPeriodEnding);
        goal.GoalId = GOAL + 1;
        InboxItem milestone = ItemOf(NoticeKind.MilestoneLate);
        milestone.TaskId = TASK + 1;
        InboxItem others = ItemOf(NoticeKind.MilestoneLate);
        others.RecipientId = RECIPIENT + 1;
        InboxItem rule = ItemOf(NoticeKind.RuleStopped);
        rule.RuleId = RULE + 1;

        Assert.All(new[] { status, goal, milestone, others, rule }, earlier => Assert.False(NoticeSuccession.IsReplacedBy(earlier, ItemOf(earlier.Kind))));
    }

    [Fact]
    public void An_item_that_names_a_round_the_later_one_does_not_stays()
    {
        InboxItem one = ItemOf(NoticeKind.ReviewDueSoon);
        one.ReviewRounds = [new InboxItemReviewRound { ReviewRoundId = 1 }];
        InboxItem both = ItemOf(NoticeKind.ReviewLate);
        both.ReviewRounds = [new InboxItemReviewRound { ReviewRoundId = 1 }, new InboxItemReviewRound { ReviewRoundId = 2 }];

        Assert.True(NoticeSuccession.IsReplacedBy(one, both));
        Assert.False(NoticeSuccession.IsReplacedBy(both, one));
    }

    [Fact]
    public void A_read_item_about_Expected_deliverables_stays()
    {
        InboxItem read = ItemOf(NoticeKind.ExpectedDeliverablesChanged);
        read.MarkSeen(DateTimeOffset.UnixEpoch);

        Assert.False(NoticeSuccession.IsReplacedBy(read, ItemOf(NoticeKind.ExpectedDeliverablesChanged)));
    }

    private static InboxItem ItemOf(NoticeKind kind)
    {
        bool isAboutTask = kind == NoticeKind.MilestoneLate || NoticeFacts.Of(kind).Opens == InboxPlace.Nothing;
        return new InboxItem
        {
            Kind = kind,
            RecipientId = RECIPIENT,
            TaskId = isAboutTask ? TASK : null,
            ProjectId = !isAboutTask && NoticeFacts.Of(kind).Opens == InboxPlace.ProjectOverview ? PROJECT : null,
            GoalId = NoticeFacts.Of(kind).Opens == InboxPlace.Goal ? GOAL : null,
            RuleId = NoticeFacts.Of(kind).Subject == InboxSubject.Rule ? RULE : null,
        };
    }
}
