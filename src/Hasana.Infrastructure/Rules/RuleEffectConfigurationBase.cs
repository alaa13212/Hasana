using Hasana.Domain.Rules;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Rules;

/// <summary>Stores what an action does by name and the tasks and Expected deliverables it adds as JSON.</summary>
internal abstract class RuleEffectConfigurationBase<TEffect> : IEntityTypeConfiguration<TEffect> where TEffect : RuleEffectBase
{
    public virtual void Configure(EntityTypeBuilder<TEffect> builder)
    {
        builder.Property(action => action.Kind).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(action => action.Status).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(action => action.Date).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(action => action.CountedFrom).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(action => action.DayUnit).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(action => action.NewTasks).IsStoredAsJson();
        builder.Property(action => action.Expected).IsStoredAsJson();
    }
}
