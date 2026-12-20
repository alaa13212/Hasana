using Hasana.Application.People;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Decisions;

/// <summary>A decided Decision request as a project lists it, with the task it was asked on.</summary>
/// <param name="SupersededBy">The Recorded decision that supersedes it; null while nothing does.</param>
public sealed record ProjectDecision(
    long RequestId,
    long TaskId,
    string TaskName,
    string Question,
    DecisionResult Result,
    PersonSummary Decider,
    DateTimeOffset DecidedAt,
    SupersedingDecisionView? SupersededBy = null)
{
    /// <summary>The Decision of a deciding <paramref name="round" /> read with its request, task, chosen option, decider and the Recorded decisions that supersede it.</summary>
    public static ProjectDecision From(DecisionRound round) =>
        new(round.RequestId, round.Request.TaskId, round.Request.Task.Name, round.Question, DecisionResult.From(round),
            PersonSummary.From(round.Decider!), round.DecidedAt!.Value, SupersedingDecisionView.From(round.Request.SupersededBy));
}
