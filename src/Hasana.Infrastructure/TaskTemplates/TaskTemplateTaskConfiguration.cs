using Hasana.Domain.TaskTemplates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Stores <see cref="TaskTemplateTask.AssigneeKind" /> as its name, and keeps the person and team a task is given to.</summary>
internal sealed class TaskTemplateTaskConfiguration : IEntityTypeConfiguration<TaskTemplateTask>
{
    private const int MAX_NAME_LENGTH = 20;

    public void Configure(EntityTypeBuilder<TaskTemplateTask> builder)
    {
        builder.Property(task => task.AssigneeKind).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
        builder.HasOne(task => task.Assignee).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(task => task.AssigneeTeam).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(task => task.AssigneeRole).WithMany().OnDelete(DeleteBehavior.SetNull);
    }
}
