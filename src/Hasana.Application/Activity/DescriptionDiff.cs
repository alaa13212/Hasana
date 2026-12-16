namespace Hasana.Application.Activity;

/// <summary>What a description change added and removed, as the reader may see it.</summary>
public sealed record DescriptionDiff(IReadOnlyList<DiffLine> Lines)
{
    /// <summary>Whether any line has an added or removed piece, or is itself added or removed.</summary>
    public bool HasChanges() => Lines.Any(line => line.Folded is null && !line.IsUnchanged());
}
