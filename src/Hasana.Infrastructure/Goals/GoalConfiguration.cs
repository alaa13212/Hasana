using Hasana.Domain.Goals;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Goals;

/// <summary>Stores a goal's period and measure beside it, names the Status update that closed it, keeps a team that has goals, and hides deleted goals.</summary>
internal sealed class GoalConfiguration : IEntityTypeConfiguration<Goal>
{
    public void Configure(EntityTypeBuilder<Goal> builder)
    {
        builder.HasQueryFilter(goal => goal.DeletedAt == null);
        builder.ComplexProperty(goal => goal.Period, period => period.HasGoalPeriod());
        builder.ComplexProperty(goal => goal.Measure, measure => measure.HasGoalMeasure());
        builder.HasOne(goal => goal.Team).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(goal => goal.ClosingUpdate).WithOne().HasForeignKey<Goal>(goal => goal.ClosingUpdateId).OnDelete(DeleteBehavior.SetNull);
        builder.HasMany(goal => goal.StatusUpdates).WithOne(update => update.Goal).HasForeignKey(update => update.GoalId);
    }
}
