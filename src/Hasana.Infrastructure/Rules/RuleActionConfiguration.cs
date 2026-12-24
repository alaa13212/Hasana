using Hasana.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Rules;

/// <summary>Stores what an action does by name, and forgets a section that is removed.</summary>
internal sealed class RuleActionConfiguration : IEntityTypeConfiguration<RuleAction>
{
    public void Configure(EntityTypeBuilder<RuleAction> builder)
    {
        builder.Property(action => action.Kind).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(action => action.Status).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.HasOne(action => action.Section).WithMany().OnDelete(DeleteBehavior.SetNull);
    }
}
