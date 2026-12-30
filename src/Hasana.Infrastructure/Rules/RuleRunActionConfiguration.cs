using Hasana.Domain.Rules;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Rules;

/// <summary>Stores what an action of a run did, and the note on it by name.</summary>
internal sealed class RuleRunActionConfiguration : RuleEffectConfigurationBase<RuleRunAction>
{
    public override void Configure(EntityTypeBuilder<RuleRunAction> builder)
    {
        base.Configure(builder);
        builder.Property(action => action.Note).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
    }
}
