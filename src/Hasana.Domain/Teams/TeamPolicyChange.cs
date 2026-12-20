using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Activity;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Teams;

/// <summary>One entry in a team's policy change list: which policy was changed.</summary>
[Index(nameof(TeamId), nameof(ChangedAt))]
public sealed class TeamPolicyChange : SettingChangeBase
{
    private const int MAX_POLICY_LENGTH = 50;

    public long TeamId { get; set; }

    [StringLength(MAX_POLICY_LENGTH)] public TeamPolicy Policy { get; set; }

    public Team Team { get; set; } = null!;
}
