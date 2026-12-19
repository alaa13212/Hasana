using Hasana.Application.People;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Decisions;

/// <summary>A decided Decision request as a project lists it, with the task it was asked on.</summary>
/// <param name="Picked">The name of the option picked, or the answer written; empty for a declined proposal.</param>
/// <param name="Comment">What the decider said beside picking an option or declining.</param>
public sealed record ProjectDecision(
    long RequestId,
    long TaskId,
    string TaskName,
    string Question,
    DecisionOutcome Outcome,
    string Picked,
    string Comment,
    PersonSummary Decider,
    DateTimeOffset DecidedAt);
