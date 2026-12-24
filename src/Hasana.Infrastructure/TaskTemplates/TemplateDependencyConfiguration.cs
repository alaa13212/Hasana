using Hasana.Domain.TaskTemplates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>Ties a dependency of a Task template to the subtask that waits and the one it waits on.</summary>
internal sealed class TemplateDependencyConfiguration : IEntityTypeConfiguration<TemplateDependency>
{
    public void Configure(EntityTypeBuilder<TemplateDependency> builder)
    {
        builder.HasOne(link => link.BlockedTask).WithMany(task => task.BlockedBy);
        builder.HasOne(link => link.BlockingTask).WithMany();
    }
}
