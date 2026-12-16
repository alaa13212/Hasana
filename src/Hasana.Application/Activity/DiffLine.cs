namespace Hasana.Application.Activity;

/// <summary>One line of a description diff, in both descriptions or only one, with its pieces in order or the unchanged lines folded into it.</summary>
/// <param name="Folded">The unchanged lines this line stands for; null for a line that is shown.</param>
public sealed record DiffLine(DiffKind Kind, IReadOnlyList<DiffPart> Parts, IReadOnlyList<DiffLine>? Folded = null)
{
    /// <summary>Whether the line is in both descriptions and every piece of it is unchanged.</summary>
    public bool IsUnchanged() => Kind == DiffKind.Same && Parts.All(part => part.Kind == DiffKind.Same);
}
