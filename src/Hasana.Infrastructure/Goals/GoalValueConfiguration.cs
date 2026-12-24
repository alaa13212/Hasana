using Hasana.Domain.Goals;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Goals;

/// <summary>Stores the way a value was measured as its name.</summary>
internal sealed class GoalValueConfiguration : IEntityTypeConfiguration<GoalValue>
{
    public void Configure(EntityTypeBuilder<GoalValue> builder) => builder.Property(value => value.Kind).HasGoalMeasureKind();
}
