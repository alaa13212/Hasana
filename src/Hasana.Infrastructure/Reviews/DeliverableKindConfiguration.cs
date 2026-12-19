using Hasana.Domain.Reviews;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Stores what a kind carries and its icon as names.</summary>
internal sealed class DeliverableKindConfiguration : IEntityTypeConfiguration<DeliverableKind>
{
    public void Configure(EntityTypeBuilder<DeliverableKind> builder)
    {
        builder.Property(kind => kind.Carries).HasConversion<string>().HasMaxLength(DeliverableConfiguration.MAX_NAME_LENGTH);
        builder.Property(kind => kind.Icon).HasConversion<string>().HasMaxLength(DeliverableConfiguration.MAX_NAME_LENGTH);
    }
}
