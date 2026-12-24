using Hasana.Domain.Goals;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Extensions;

internal static class GoalMeasureExtensions
{
    private const int MAX_KIND_LENGTH = 20;

    /// <summary>Stores the way of measuring as its name.</summary>
    public static PropertyBuilder<GoalMeasureKind> HasGoalMeasureKind(this PropertyBuilder<GoalMeasureKind> kind) => kind.HasConversion<string>().HasMaxLength(MAX_KIND_LENGTH);

    /// <summary>Stores the measure's kind as its name.</summary>
    public static void HasGoalMeasure(this ComplexPropertyBuilder<GoalMeasure> measure) =>
        measure.Property(value => value.Kind).HasConversion<string>().HasMaxLength(MAX_KIND_LENGTH);
}
