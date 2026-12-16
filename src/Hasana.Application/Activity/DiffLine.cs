namespace Hasana.Application.Activity;

/// <summary>One line of a description diff: its pieces in order, or a stretch of unchanged lines left out.</summary>
/// <param name="HiddenLines">How many unchanged lines this line stands for; 0 for a line that is shown.</param>
public sealed record DiffLine(IReadOnlyList<DiffPart> Parts, int HiddenLines = 0);
