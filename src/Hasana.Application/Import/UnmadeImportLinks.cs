namespace Hasana.Application.Import;

/// <summary>
///     The links a load's failed link step could not make that the reader may see, at most <see cref="MAX_SHOWN" /> of them between tasks the reader may read, and whether there are
///     more.
/// </summary>
public sealed record UnmadeImportLinks(IReadOnlyList<UnmadeImportLink> Shown, bool HasMore)
{
    /// <summary>The most links shown.</summary>
    public const int MAX_SHOWN = 20;

    /// <summary>No unmade links.</summary>
    public static readonly UnmadeImportLinks NONE = new([], false);
}
