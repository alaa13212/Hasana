using Hasana.Domain.People;

namespace Hasana.Domain.Activity;

/// <summary>An Actor changing a description from <paramref name="Before" /> to <paramref name="After" />, its writing <paramref name="Version" />, at <paramref name="At" />.</summary>
public readonly record struct DescriptionEditBy(Maker By, DateTimeOffset At, string Before, string After, int Version);
