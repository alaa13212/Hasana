using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Stores <see cref="TaskItem.Status" /> as its name, relates a subtask to its section, apart from the task a section belongs to, hides deleted tasks and indexes them by when they were deleted.</summary>
internal sealed class TaskItemConfiguration : IEntityTypeConfiguration<TaskItem>
{
    private const int MAX_STATUS_LENGTH = 30;

    public void Configure(EntityTypeBuilder<TaskItem> builder)
    {
        builder.Property(task => task.Status).HasConversion<string>().HasMaxLength(MAX_STATUS_LENGTH);
        builder.HasOne(task => task.Section).WithMany();
        builder.HasQueryFilter(task => task.DeletedAt == null);
        builder.IndexDeleted();
    }
}
