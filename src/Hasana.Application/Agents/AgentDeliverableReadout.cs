using Hasana.Domain.Reviews;

namespace Hasana.Application.Agents;

/// <summary>What is read beside a deliverable for an agent: what heads it in its review, and the verdicts of all its rounds.</summary>
public readonly record struct AgentDeliverableReadout(DeliverableHeading Heading, IReadOnlyList<AgentVerdict> Verdicts);
