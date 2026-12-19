using System.ComponentModel.DataAnnotations;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Capacity;

/// <summary>The Weekly capacity one member has for one measure in place of the workspace default.</summary>
[Index(nameof(PersonId), nameof(Kind), nameof(FieldName), IsUnique = true)]
public sealed class WeeklyCapacityOverride
{
    public long Id { get; set; }

    public long PersonId { get; set; }

    public CapacityMeasureKind Kind { get; set; }

    [StringLength(CapacityMeasure.MAX_FIELD_NAME_LENGTH)] public string FieldName { get; set; } = string.Empty;

    /// <summary>The most the member should carry in a week, from 0.</summary>
    public decimal Value { get; set; }

    public Person Person { get; set; } = null!;
}
