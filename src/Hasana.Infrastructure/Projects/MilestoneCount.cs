namespace Hasana.Infrastructure.Projects;

/// <summary>How many Milestones a project owns, and how many of them are reached.</summary>
internal readonly record struct MilestoneCount(int Count, int ReachedCount);
