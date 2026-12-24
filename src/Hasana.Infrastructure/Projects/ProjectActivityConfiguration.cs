using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Projects;

/// <summary>Stores <see cref="ProjectActivity.Kind" /> as its name, keeps the person who made a change, and forgets a Rule that is purged.</summary>
internal sealed class ProjectActivityConfiguration : IEntityTypeConfiguration<ProjectActivity>
{
    private const int MAX_KIND_LENGTH = 30;

    public void Configure(EntityTypeBuilder<ProjectActivity> builder)
    {
        builder.Property(activity => activity.Kind).HasConversion<string>().HasMaxLength(MAX_KIND_LENGTH);
        builder.HasOne(activity => activity.Actor).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(activity => activity.Rule).WithMany().OnDelete(DeleteBehavior.SetNull);
    }
}
