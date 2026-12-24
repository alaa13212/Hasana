using Hasana.Domain.Activity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Activity;

/// <summary>Stores <see cref="TaskActivity.Kind" /> as its name, keeps the people named by a change, and forgets a Rule that is purged.</summary>
internal sealed class TaskActivityConfiguration : IEntityTypeConfiguration<TaskActivity>
{
    private const int MAX_KIND_LENGTH = 30;

    public void Configure(EntityTypeBuilder<TaskActivity> builder)
    {
        builder.Property(activity => activity.Kind).HasConversion<string>().HasMaxLength(MAX_KIND_LENGTH);
        builder.HasOne(activity => activity.Actor).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(activity => activity.SetOffBy).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(activity => activity.Rule).WithMany().OnDelete(DeleteBehavior.SetNull);
    }
}
