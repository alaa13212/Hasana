using Hasana.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Rules;

/// <summary>Stores the kind of a thing that is gone by name.</summary>
internal sealed class RuleGoneNameConfiguration : IEntityTypeConfiguration<RuleGoneName>
{
    public void Configure(EntityTypeBuilder<RuleGoneName> builder) => builder.Property(gone => gone.Thing).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
}
