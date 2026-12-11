using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Stores <see cref="TaskItem.Status" /> as its name.</summary>
internal sealed class TaskItemConfiguration : IEntityTypeConfiguration<TaskItem>
{
    private const int MAX_STATUS_LENGTH = 30;

    public void Configure(EntityTypeBuilder<TaskItem> builder) =>
        builder.Property(task => task.Status).HasConversion<string>().HasMaxLength(MAX_STATUS_LENGTH);
}
