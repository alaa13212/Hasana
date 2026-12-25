using Hasana.Domain.Comments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Mentions;

/// <summary>Stores the kinds of a pending Mention as their names.</summary>
internal sealed class PendingMentionConfiguration : IEntityTypeConfiguration<PendingMention>
{
    private const int MAX_KIND_LENGTH = 20;

    public void Configure(EntityTypeBuilder<PendingMention> builder)
    {
        builder.Property(mention => mention.ItemKind).HasConversion<string>().HasMaxLength(MAX_KIND_LENGTH);
        builder.Property(mention => mention.Kind).HasConversion<string>().HasMaxLength(MAX_KIND_LENGTH);
        builder.HasOne(mention => mention.Writer).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.Ignore(mention => mention.Link);
    }
}
