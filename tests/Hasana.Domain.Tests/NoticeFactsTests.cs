using Hasana.Domain.Inbox;

namespace Hasana.Domain.Tests;

public sealed class NoticeFactsTests
{
    [Fact]
    public void The_kinds_that_tell_of_a_mention_are_those_named_so() =>
        Assert.All(Enum.GetValues<NoticeKind>(), kind => Assert.Equal(kind.ToString().StartsWith("Mentioned", StringComparison.Ordinal), NoticeFacts.Of(kind).IsMention));

    [Fact]
    public void The_kinds_that_tell_of_a_replaced_text_are_those_named_so() =>
        Assert.All(Enum.GetValues<NoticeKind>(), kind => Assert.Equal(kind.ToString().EndsWith("DescriptionReplaced", StringComparison.Ordinal), NoticeFacts.Of(kind).IsReplacedText));

    [Theory]
    [InlineData(NoticeStake.None, InboxQueue.Activity)]
    [InlineData(NoticeStake.Requester, InboxQueue.WaitingOnOthers)]
    [InlineData(NoticeStake.Assignee, InboxQueue.Activity)]
    [InlineData(NoticeStake.Requester | NoticeStake.Assignee, InboxQueue.WaitingOnOthers)]
    public void Only_a_recipient_with_a_waiting_stake_gets_the_notice_in_Waiting_on_others(NoticeStake stake, InboxQueue queue) =>
        Assert.Equal(queue, InboxItem.QueueOf(NoticeKind.Declined, stake));

    [Fact]
    public void What_asks_most_of_a_recipient_weighs_most()
    {
        (NoticeKind Kind, NoticeStake Stake)[][] weights =
        [
            [(NoticeKind.ReviewRequested, NoticeStake.None), (NoticeKind.DecisionLate, NoticeStake.Assignee), (NoticeKind.QuestionAsked, NoticeStake.Requester)],
            [(NoticeKind.Assigned, NoticeStake.Requester)],
            [(NoticeKind.LandedInIntake, NoticeStake.None), (NoticeKind.TeamReviewRequested, NoticeStake.None), (NoticeKind.TriageTargetPassed, NoticeStake.Requester)],
            [(NoticeKind.WorkRejected, NoticeStake.Requester), (NoticeKind.ReviewApproved, NoticeStake.Assignee), (NoticeKind.BlockingTaskCompleted, NoticeStake.Assignee)],
            [(NoticeKind.DueDateChanged, NoticeStake.Requester), (NoticeKind.DueDateChangeUndone, NoticeStake.Requester)],
            [(NoticeKind.MentionedYou, NoticeStake.Requester)],
            [(NoticeKind.MentionedYourTeam, NoticeStake.Assignee)],
            [(NoticeKind.MilestoneLate, NoticeStake.None), (NoticeKind.QuestionAnswered, NoticeStake.None), (NoticeKind.BlockingTaskAdded, NoticeStake.Assignee), (NoticeKind.LeftInConflict, NoticeStake.Assignee)],
            [(NoticeKind.DueDatePassedRequested, NoticeStake.Requester), (NoticeKind.DueDateExtendedPastRequested, NoticeStake.None), (NoticeKind.DueDateChangeUndone, NoticeStake.None)],
            [(NoticeKind.TaskCommented, NoticeStake.Requester)],
        ];

        Assert.Equal(Enum.GetValues<NoticeWeight>().Order(),
            weights.Select(alike => Assert.Single(alike.Select(told => NoticeFacts.WeightOf(told.Kind, InboxItem.QueueOf(told.Kind, told.Stake))).Distinct())));
    }
}
