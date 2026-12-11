using Hasana.Domain.Activity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Activity;

/// <summary>Stores <see cref="TaskActivity.Kind" /> as its name, and keeps the person who made a change.</summary>
internal sealed class TaskActivityConfiguration : IEntityTypeConfiguration<TaskActivity>
{
    private const int MAX_KIND_LENGTH = 30;

    public void Configure(EntityTypeBuilder<TaskActivity> builder)
    {
        builder.Property(activity => activity.Kind).HasConversion<string>().HasMaxLength(MAX_KIND_LENGTH);
        builder.HasOne(activity => activity.Actor).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
