using Hasana.Domain.Inbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Stores a delivery's channel as its name.</summary>
internal sealed class NoticeDeliveryConfiguration : IEntityTypeConfiguration<NoticeDelivery>
{
    private const int MAX_NAME_LENGTH = 20;

    public void Configure(EntityTypeBuilder<NoticeDelivery> builder) => builder.Property(delivery => delivery.Channel).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
}
