using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Capacity;

/// <summary>The Weekly capacity the workspace gives every member for one measure, unless they have an override.</summary>
[Index(nameof(Kind), nameof(FieldName), IsUnique = true)]
public sealed class WeeklyCapacityDefault
{
    /// <summary>The tasks a week a member carries until the workspace says otherwise.</summary>
    public const int DEFAULT_TASK_COUNT = 6;

    public long Id { get; set; }

    public CapacityMeasureKind Kind { get; set; }

    [StringLength(CapacityMeasure.MAX_FIELD_NAME_LENGTH)] public string FieldName { get; set; } = string.Empty;

    /// <summary>The most a member should carry in a week, from 0.</summary>
    public decimal Value { get; set; }
}
