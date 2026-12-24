using Hasana.Domain.Goals;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Extensions;

internal static class GoalPeriodExtensions
{
    private const int MAX_KIND_LENGTH = 10;

    /// <summary>Stores the period's kind as its name.</summary>
    public static void HasGoalPeriod(this ComplexPropertyBuilder<GoalPeriod> period) =>
        period.Property(value => value.Kind).HasConversion<string>().HasMaxLength(MAX_KIND_LENGTH);
}
