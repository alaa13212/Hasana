using System.ComponentModel;

namespace Hasana.Application.Agents.Tools;

/// <summary>The tools that answer what waits for the agent's person: reviews and Decision requests, each as the person could in the app.</summary>
public interface IAgentReviewTools
{
    [AgentTool("give_verdict", "Give a verdict", IsReview = true)]
    [Description("Gives the verdict of the person you act for on one deliverable of a task's review: Approve, RequestChanges, Reject or Comment, which decides nothing. It counts as their own, shows marked [bot], and the assignee, or the round's Author while there is none, is told; there is no Undo. " +
                 "Read the task with get_task first, and what is attached to the round. Every verdict but Approve needs a comment (Mentions are links such as [Huda](hasana:person/12), and those mentioned are told). " +
                 "ReviewRoundOver says that the round you name is over or was followed by another, and ReviewAttachmentsChanged that its attachments changed since the revision you read: read the task again before you answer. " +
                 "The person gives one Approve, RequestChanges or Reject a round, and any number of comments. A pull request takes its verdicts on GitHub. " +
                 AgentToolText.REVIEWED_TEXT +
                 AgentToolText.WRITTEN_MARKDOWN)]
    Task GiveVerdictAsync(AgentVerdictAnswer verdict, CancellationToken cancellationToken);

    [AgentTool("answer_decision", "Answer a Decision request", IsReview = true)]
    [Description("Answers one Decision request for the person you act for, its decider: OptionPicked with the optionId of one of its options; Answered with an answer in words; RevisionAsked (None of these, revise), which sends it back to its Author; or Declined (Decline the proposal), which is the decision. Every outcome but OptionPicked needs the answer. " +
                 "It counts as their own, shows marked [bot], and whoever asked and the assignee are told; a request is answered once, and there is no Undo. " +
                 "Read the task with get_task first. DecisionChanged says that the request or its attachments changed since the version you read: read the task again before you answer. " +
                 "In the answer, Mentions are links such as [Huda](hasana:person/12), and those mentioned are told. " +
                 AgentToolText.REVIEWED_TEXT +
                 AgentToolText.WRITTEN_MARKDOWN)]
    Task AnswerDecisionAsync(AgentDecisionAnswer decision, CancellationToken cancellationToken);
}
