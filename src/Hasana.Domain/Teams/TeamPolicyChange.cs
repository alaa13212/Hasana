using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Teams;

/// <summary>One entry in a team's policy change list: who changed which policy, from what, to what and when.</summary>
[Index(nameof(TeamId), nameof(ChangedAt))]
public sealed class TeamPolicyChange
{
    private const int MAX_POLICY_LENGTH = 50;

    public long Id { get; set; }

    public long TeamId { get; set; }

    [StringLength(MAX_POLICY_LENGTH)] public TeamPolicy Policy { get; set; }

    /// <summary>The value before, one string per part.</summary>
    public string[] From { get; set; } = [];

    /// <summary>The value after, one string per part.</summary>
    public string[] To { get; set; } = [];

    public long ChangedById { get; set; }

    /// <summary>The person's name when the change was made.</summary>
    [StringLength(DisplayName.MAX_LENGTH)] public string ChangedByName { get; set; } = string.Empty;

    public DateTimeOffset ChangedAt { get; set; }

    public Team Team { get; set; } = null!;

    /// <summary>The person who made the change.</summary>
    public Person ChangedBy { get; set; } = null!;
}
