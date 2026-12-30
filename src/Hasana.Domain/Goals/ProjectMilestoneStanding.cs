using Hasana.Domain.Projects;

namespace Hasana.Domain.Goals;

/// <summary>How many Milestones a Delivery project owns, Rejected ones aside and whoever may read them, and how many it reached.</summary>
/// <param name="LastReported">The project's status, from its latest Status update; null for none.</param>
public readonly record struct ProjectMilestoneStanding(int Count, int ReachedCount, StatusUpdateValue? LastReported);
