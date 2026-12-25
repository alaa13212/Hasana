using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Names;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Rules;

/// <summary>A Custom field that conditions of a <see cref="Rule" /> of an Intake ask for by name and kind, in whichever project it is, however many of them do.</summary>
[PrimaryKey(nameof(RuleId), nameof(Name), nameof(Kind))]
[Index(nameof(Name))]
public sealed class RuleFieldNaming
{
    public long RuleId { get; set; }

    /// <summary>The name of the field, lower-cased.</summary>
    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    public CustomFieldKind Kind { get; set; }

    /// <summary>The ids of the Custom fields on the list of a project that had the name and kind when the Rule was saved, and of each that lost the name since, purged ones too.</summary>
    public long[] FieldIds { get; set; } = [];

    /// <summary>What the conditions ask for.</summary>
    [NotMapped] public NamedField Field => new(Name, Kind);

    public Rule Rule { get; set; } = null!;
}
