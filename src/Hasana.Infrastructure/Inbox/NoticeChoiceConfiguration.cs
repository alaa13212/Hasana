using Hasana.Domain.Inbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Stores a choice's channel and topic as their names.</summary>
internal sealed class NoticeChoiceConfiguration : IEntityTypeConfiguration<NoticeChoice>
{
    private const int MAX_NAME_LENGTH = 20;

    public void Configure(EntityTypeBuilder<NoticeChoice> builder)
    {
        builder.Property(choice => choice.Channel).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
        builder.Property(choice => choice.Topic).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
    }
}
