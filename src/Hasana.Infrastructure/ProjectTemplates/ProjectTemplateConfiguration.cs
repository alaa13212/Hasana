using Hasana.Domain.ProjectTemplates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>Leaves out deleted project templates, stores the kind and visibilities of one as their names, and keeps the people who made and changed it.</summary>
internal sealed class ProjectTemplateConfiguration : IEntityTypeConfiguration<ProjectTemplate>
{
    private const int MAX_ENUM_NAME_LENGTH = 20;

    public void Configure(EntityTypeBuilder<ProjectTemplate> builder)
    {
        builder.HasQueryFilter(template => template.DeletedAt == null);
        builder.Property(template => template.Kind).HasConversion<string>().HasMaxLength(MAX_ENUM_NAME_LENGTH);
        builder.Property(template => template.Visibility).HasConversion<string>().HasMaxLength(MAX_ENUM_NAME_LENGTH);
        builder.Property(template => template.ProjectVisibility).HasConversion<string>().HasMaxLength(MAX_ENUM_NAME_LENGTH);
        builder.HasOne(template => template.CreatedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(template => template.ChangedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(template => template.Views).WithOne(view => view.ProjectTemplate).HasForeignKey(view => view.ProjectTemplateId).OnDelete(DeleteBehavior.Cascade);
    }
}
