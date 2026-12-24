using Hasana.Domain.ProjectTemplates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>Stores a project template's kind and visibilities as their names, and keeps the people who made and changed it.</summary>
internal sealed class ProjectTemplateConfiguration : IEntityTypeConfiguration<ProjectTemplate>
{
    private const int MAX_ENUM_NAME_LENGTH = 20;

    public void Configure(EntityTypeBuilder<ProjectTemplate> builder)
    {
        builder.Property(template => template.Kind).HasConversion<string>().HasMaxLength(MAX_ENUM_NAME_LENGTH);
        builder.Property(template => template.Visibility).HasConversion<string>().HasMaxLength(MAX_ENUM_NAME_LENGTH);
        builder.Property(template => template.ProjectVisibility).HasConversion<string>().HasMaxLength(MAX_ENUM_NAME_LENGTH);
        builder.HasOne(template => template.CreatedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(template => template.ChangedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(template => template.Views).WithOne(view => view.ProjectTemplate).HasForeignKey(view => view.ProjectTemplateId).OnDelete(DeleteBehavior.Cascade);
    }
}
