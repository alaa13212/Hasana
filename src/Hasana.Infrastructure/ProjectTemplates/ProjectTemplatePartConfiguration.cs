using Hasana.Domain.ProjectTemplates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>Stores what a part of a project template is by name, and keeps the person who saved it.</summary>
internal sealed class ProjectTemplatePartConfiguration : IEntityTypeConfiguration<ProjectTemplatePart>
{
    private const int MAX_ENUM_NAME_LENGTH = 20;

    public void Configure(EntityTypeBuilder<ProjectTemplatePart> builder)
    {
        builder.Property(part => part.Kind).HasConversion<string>().HasMaxLength(MAX_ENUM_NAME_LENGTH);
        builder.HasOne(part => part.ProjectTemplate).WithMany(template => template.Parts).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(part => part.SavedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
