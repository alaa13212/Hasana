using System.ComponentModel.DataAnnotations;

namespace Hasana.Domain.Teams;

/// <summary>A sign-in provider group seen in someone's ID token, and when it was last seen.</summary>
public sealed class SeenGroup
{
    /// <summary>How long after it was last seen a group is still offered for mapping.</summary>
    public static readonly TimeSpan RECENT = TimeSpan.FromDays(30);

    /// <summary>The group's name exactly as the sign-in provider sends it.</summary>
    [Key] [StringLength(GroupMapping.MAX_GROUP_LENGTH)] public string Name { get; set; } = string.Empty;

    public DateTimeOffset LastSeenAt { get; set; }
}
