using Hasana.Domain;

namespace Hasana.Infrastructure.Mentions;

/// <summary>An item a person may find by its name.</summary>
internal record NamedCandidate : INamed
{
    public required long Id { get; init; }

    public required string Name { get; init; }

    /// <summary>The folded text a search matches the item by, which starts with its name.</summary>
    public required string SearchText { get; init; }

    /// <summary>Whether the item is a closed task or goal or an archived project.</summary>
    public required bool IsClosed { get; init; }

    /// <summary>Whether the item stands before others that match as well: a task of the project written in, or a project, team or portfolio the person pinned.</summary>
    public required bool IsPreferred { get; init; }
}
