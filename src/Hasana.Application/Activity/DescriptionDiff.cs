namespace Hasana.Application.Activity;

/// <summary>What a description change added and removed, as the reader may see it.</summary>
public sealed record DescriptionDiff(IReadOnlyList<DiffLine> Lines);
