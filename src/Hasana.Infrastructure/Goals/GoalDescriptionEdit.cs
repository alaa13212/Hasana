namespace Hasana.Infrastructure.Goals;

/// <summary>The description of the goal with <paramref name="GoalId" /> changing from <paramref name="Before" /> to <paramref name="After" />, its writing <paramref name="Version" />.</summary>
internal readonly record struct GoalDescriptionEdit(long GoalId, string Before, string After, int Version);
