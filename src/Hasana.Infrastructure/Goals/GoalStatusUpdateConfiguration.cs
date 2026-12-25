using Hasana.Domain.Goals;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Goals;

/// <summary>Stores a goal's Status update with its status as its name and how far the goal was beside it.</summary>
internal sealed class GoalStatusUpdateConfiguration : IEntityTypeConfiguration<GoalStatusUpdate>
{
    public void Configure(EntityTypeBuilder<GoalStatusUpdate> builder)
    {
        builder.Property(update => update.Value).HasGoalStatus();
        builder.ComplexProperty(update => update.Progress, progress => progress.ComplexProperty(standing => standing.Measure, measure => measure.HasGoalMeasure()));
    }
}
