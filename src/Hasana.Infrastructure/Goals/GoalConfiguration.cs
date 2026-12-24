using Hasana.Domain.Goals;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Goals;

/// <summary>Stores a goal's period beside it, and keeps a team that has goals.</summary>
internal sealed class GoalConfiguration : IEntityTypeConfiguration<Goal>
{
    public void Configure(EntityTypeBuilder<Goal> builder)
    {
        builder.ComplexProperty(goal => goal.Period, period => period.HasGoalPeriod());
        builder.HasOne(goal => goal.Team).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
