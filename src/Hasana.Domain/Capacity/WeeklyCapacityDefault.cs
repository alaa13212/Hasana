using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Capacity;

/// <summary>The Weekly capacity the workspace gives every member for one measure, unless they have an override.</summary>
[Index(nameof(Kind), nameof(FieldName), IsUnique = true)]
public sealed class WeeklyCapacityDefault : WeeklyCapacityBase;
