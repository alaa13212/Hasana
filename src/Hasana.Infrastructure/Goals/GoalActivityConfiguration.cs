using Hasana.Domain.Goals;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Goals;

/// <summary>Stores <see cref="GoalActivity.Kind" /> as its name, and keeps the people an entry names.</summary>
internal sealed class GoalActivityConfiguration : IEntityTypeConfiguration<GoalActivity>
{
    private const int MAX_KIND_LENGTH = 30;

    public void Configure(EntityTypeBuilder<GoalActivity> builder)
    {
        builder.Property(activity => activity.Kind).HasConversion<string>().HasMaxLength(MAX_KIND_LENGTH);
        builder.ComplexProperty(activity => activity.FromPeriod, period => period.HasGoalPeriod());
        builder.ComplexProperty(activity => activity.ToPeriod, period => period.HasGoalPeriod());
        builder.HasOne(activity => activity.Actor).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(activity => activity.FromOwner).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(activity => activity.ToOwner).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
