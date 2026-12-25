using Hasana.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Projects;

/// <summary>Stores a project's Status update with its status as its name, and keeps the person who posted an update.</summary>
internal sealed class StatusUpdateConfiguration : IEntityTypeConfiguration<StatusUpdate>
{
    private const int MAX_VALUE_LENGTH = 20;

    public void Configure(EntityTypeBuilder<StatusUpdate> builder)
    {
        builder.Property(update => update.Value).HasConversion<string>().HasMaxLength(MAX_VALUE_LENGTH);
        builder.HasOne(update => update.Author).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
