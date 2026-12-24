using Hasana.Domain.Push;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Push;

/// <summary>Stores a choice's topic as its name.</summary>
internal sealed class PushChoiceConfiguration : IEntityTypeConfiguration<PushChoice>
{
    private const int MAX_NAME_LENGTH = 20;

    public void Configure(EntityTypeBuilder<PushChoice> builder) => builder.Property(choice => choice.Topic).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
}
