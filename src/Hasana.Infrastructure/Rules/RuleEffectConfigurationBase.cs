using System.Text.Json;
using Hasana.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Rules;

/// <summary>Stores what an action does by name and the tasks it makes as JSON.</summary>
internal abstract class RuleEffectConfigurationBase<TEffect> : IEntityTypeConfiguration<TEffect> where TEffect : RuleEffectBase
{
    public virtual void Configure(EntityTypeBuilder<TEffect> builder)
    {
        builder.Property(action => action.Kind).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(action => action.Status).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(action => action.Date).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(action => action.CountedFrom).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(action => action.DayUnit).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(action => action.NewTasks).HasColumnType("jsonb")
            .HasConversion(tasks => JsonSerializer.Serialize(tasks, JsonSerializerOptions.Web), json => JsonSerializer.Deserialize<RuleNewTasks>(json, JsonSerializerOptions.Web));
    }
}
