using Hasana.Domain.TaskTemplates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Leaves out deleted Task templates and those of a deleted project or project template, has each belong to a project or a project template, and keeps the people who made and changed one.</summary>
internal sealed class TaskTemplateConfiguration : IEntityTypeConfiguration<TaskTemplate>
{
    private const string ONE_OWNER_CONSTRAINT = "ck_task_templates_one_owner";

    public void Configure(EntityTypeBuilder<TaskTemplate> builder)
    {
        builder.HasQueryFilter(template => template.DeletedAt == null && (template.ProjectId == null || template.Project != null) && (template.ProjectTemplateId == null || template.ProjectTemplate != null));
        builder.ToTable(table => table.HasCheckConstraint(ONE_OWNER_CONSTRAINT, "num_nonnulls(project_id, project_template_id) = 1"));
        builder.HasOne(template => template.Project).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(template => template.ProjectTemplate).WithMany(template => template.TaskTemplates).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(template => template.CreatedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(template => template.ChangedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
