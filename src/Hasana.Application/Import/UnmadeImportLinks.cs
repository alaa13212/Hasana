namespace Hasana.Application.Import;

/// <summary>
///     The links between tasks that a load's failed link step did not make and the reader may see, at most <see cref="MAX_SHOWN" /> of them between tasks the reader may read, and whether
///     there are more. Links to projects are not among them.
/// </summary>
public sealed record UnmadeImportLinks(IReadOnlyList<UnmadeImportLink> Shown, bool HasMore)
{
    /// <summary>The most links shown.</summary>
    public const int MAX_SHOWN = 20;

    /// <summary>No unmade links between tasks.</summary>
    public static readonly UnmadeImportLinks NONE = new([], false);
}
