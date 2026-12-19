namespace Hasana.Domain.Activity;

/// <summary>A person, in one mode, changing a description from <paramref name="Before" /> to <paramref name="After" /> at <paramref name="At" />.</summary>
public readonly record struct DescriptionEditBy(long ActorId, bool IsByAgent, DateTimeOffset At, string Before, string After);
