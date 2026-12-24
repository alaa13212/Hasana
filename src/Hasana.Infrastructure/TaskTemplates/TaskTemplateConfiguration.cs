using Hasana.Domain.TaskTemplates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Leaves out the Task templates of a deleted project, and keeps the people who made and changed one.</summary>
internal sealed class TaskTemplateConfiguration : IEntityTypeConfiguration<TaskTemplate>
{
    public void Configure(EntityTypeBuilder<TaskTemplate> builder)
    {
        builder.HasQueryFilter(template => template.Project != null!);
        builder.HasOne(template => template.CreatedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(template => template.ChangedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
