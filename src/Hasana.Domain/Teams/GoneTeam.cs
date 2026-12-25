using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Names;

namespace Hasana.Domain.Teams;

/// <summary>What a deleted team was called, for the texts and Rules that still name it.</summary>
public sealed class GoneTeam : INamed
{
    /// <summary>The id the team had.</summary>
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public long Id { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;
}
