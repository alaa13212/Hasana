namespace Hasana.Application.Activity;

/// <summary>One line of a description diff, in both descriptions or only one, with its pieces in order or the unchanged lines folded into it.</summary>
/// <param name="Folded">The unchanged lines this line stands for; null for a line that is shown.</param>
public sealed record DiffLine(DiffKind Kind, IReadOnlyList<DiffPart> Parts, IReadOnlyList<DiffLine>? Folded = null)
{
    /// <summary>A line of <paramref name="parts" />.</summary>
    public static DiffLine Of(DiffKind kind, IReadOnlyList<DiffPart> parts) => new(kind, parts);

    /// <summary>The line that stands for the unchanged <paramref name="lines" />.</summary>
    public static DiffLine Folding(IReadOnlyList<DiffLine> lines) => new(DiffKind.Same, [], lines);

    /// <summary>Whether the line is in both descriptions and every piece of it is unchanged.</summary>
    public bool IsUnchanged() => Kind == DiffKind.Same && Parts.All(part => part.Kind == DiffKind.Same);
}
