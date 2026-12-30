using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Hides the homes of deleted tasks and the homes in deleted projects.</summary>
internal sealed class TaskHomeConfiguration : IEntityTypeConfiguration<TaskHome>
{
    public void Configure(EntityTypeBuilder<TaskHome> builder)
    {
        builder.HasQueryFilter(home => home.Task.DeletedAt == null && home.Project.DeletedAt == null);
        builder.HasOne(home => home.RemovedSection).WithMany().OnDelete(DeleteBehavior.SetNull);
    }
}
