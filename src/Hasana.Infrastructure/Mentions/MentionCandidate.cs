namespace Hasana.Infrastructure.Mentions;

/// <summary>A row a typed name may mean, before it is ranked.</summary>
internal sealed class MentionCandidate
{
    public long Id { get; init; }

    public string Name { get; init; } = string.Empty;

    /// <summary>The folded text a search matches the row by, which starts with its name.</summary>
    public string SearchText { get; init; } = string.Empty;

    /// <summary>Whether the row is a closed task.</summary>
    public bool IsClosed { get; init; }

    /// <summary>Whether the row is a task of the project written in.</summary>
    public bool IsHere { get; init; }
}
