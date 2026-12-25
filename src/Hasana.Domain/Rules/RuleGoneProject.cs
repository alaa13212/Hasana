using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Domain.Rules;

/// <summary>Who could read a purged project, for the <see cref="RuleGoneName" /> of it and of what was in it.</summary>
public sealed class RuleGoneProject
{
    [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
    public long ProjectId { get; set; }

    public long TeamId { get; set; }

    public ItemVisibility Visibility { get; set; }

    /// <summary>The ids of its Project members.</summary>
    public long[] MemberIds { get; set; } = [];

    public Team Team { get; set; } = null!;
}
