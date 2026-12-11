using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Projects;

/// <summary>Stores <see cref="Project.Kind" /> as its name.</summary>
internal sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    private const int MAX_KIND_LENGTH = 20;

    public void Configure(EntityTypeBuilder<Project> builder) =>
        builder.Property(project => project.Kind).HasConversion<string>().HasMaxLength(MAX_KIND_LENGTH);
}
