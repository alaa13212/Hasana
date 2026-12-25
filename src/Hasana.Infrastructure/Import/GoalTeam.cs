using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>A Goal team row and the id of the team its goals go to as the project rows stand, null for none.</summary>
internal readonly record struct GoalTeam(AsanaGoalTeam Row, long? TeamId);
