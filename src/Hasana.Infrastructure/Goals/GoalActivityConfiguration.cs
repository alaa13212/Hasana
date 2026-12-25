using Hasana.Domain.Goals;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Goals;

/// <summary>Stores <see cref="GoalActivity.Kind" />, <see cref="GoalActivity.ItemKind" /> and <see cref="GoalActivity.Status" /> as their names, keeps the people an entry names, and keeps an entry whose connected item goes.</summary>
internal sealed class GoalActivityConfiguration : IEntityTypeConfiguration<GoalActivity>
{
    private const int MAX_KIND_LENGTH = 30;

    public void Configure(EntityTypeBuilder<GoalActivity> builder)
    {
        builder.Property(activity => activity.Kind).HasConversion<string>().HasMaxLength(MAX_KIND_LENGTH);
        builder.Property(activity => activity.ItemKind).HasConversion<string>().HasMaxLength(MAX_KIND_LENGTH);
        builder.Property(activity => activity.Status).HasGoalStatus();
        builder.ComplexProperty(activity => activity.FromPeriod, period => period.HasGoalPeriod());
        builder.ComplexProperty(activity => activity.ToPeriod, period => period.HasGoalPeriod());
        builder.ComplexProperty(activity => activity.FromMeasure, measure => measure.HasGoalMeasure());
        builder.ComplexProperty(activity => activity.ToMeasure, measure => measure.HasGoalMeasure());
        builder.HasOne(activity => activity.Goal).WithMany();
        builder.HasOne(activity => activity.Subgoal).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(activity => activity.Project).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(activity => activity.Portfolio).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(activity => activity.Actor).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(activity => activity.FromOwner).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(activity => activity.ToOwner).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
