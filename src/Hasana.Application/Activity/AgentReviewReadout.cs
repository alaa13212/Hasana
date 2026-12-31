using Hasana.Domain.Reviews;

namespace Hasana.Application.Activity;

/// <summary>What is read beside a round of a review an agent asked for: where its task stands, and what heads its Deliverable.</summary>
public readonly record struct AgentReviewReadout(AgentActionPlace Place, DeliverableHeading Heading);
