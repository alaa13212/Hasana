using Hasana.Domain.Comments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Comments;

/// <summary>Stores <see cref="Mention.Kind" /> as its name.</summary>
internal sealed class MentionConfiguration : IEntityTypeConfiguration<Mention>
{
    private const int MAX_KIND_LENGTH = 20;

    public void Configure(EntityTypeBuilder<Mention> builder) =>
        builder.Property(mention => mention.Kind).HasConversion<string>().HasMaxLength(MAX_KIND_LENGTH);
}
