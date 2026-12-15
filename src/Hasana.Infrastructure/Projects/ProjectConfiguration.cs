using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Projects;

/// <summary>Stores <see cref="Project.Kind" /> and <see cref="Project.Visibility" /> as their names, and hides deleted projects.</summary>
internal sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    private const int MAX_ENUM_NAME_LENGTH = 20;

    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.Property(project => project.Kind).HasConversion<string>().HasMaxLength(MAX_ENUM_NAME_LENGTH);
        builder.Property(project => project.Visibility).HasConversion<string>().HasMaxLength(MAX_ENUM_NAME_LENGTH);
        builder.HasQueryFilter(project => project.DeletedAt == null);
    }
}
