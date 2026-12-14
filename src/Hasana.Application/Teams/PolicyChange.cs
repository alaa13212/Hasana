using Hasana.Domain.Teams;

namespace Hasana.Application.Teams;

/// <summary>One team policy change in a team's change list, with the values it recorded when it was made.</summary>
public sealed record PolicyChange
{
    /// <summary>The policy changed.</summary>
    public TeamPolicy Policy { get; init; }

    /// <summary>The policy's value before.</summary>
    public IReadOnlyList<string> From { get; init; } = [];

    /// <summary>The policy's value after.</summary>
    public IReadOnlyList<string> To { get; init; } = [];

    /// <summary>The name of the person who made the change.</summary>
    public string ChangedBy { get; init; } = string.Empty;

    public DateTimeOffset ChangedAt { get; init; }

    /// <summary>Maps a stored <see cref="TeamPolicyChange" /> to its view.</summary>
    public static PolicyChange FromEntity(TeamPolicyChange change) => new()
    {
        Policy = change.Policy,
        From = change.From,
        To = change.To,
        ChangedBy = change.ChangedByName,
        ChangedAt = change.ChangedAt,
    };
}
