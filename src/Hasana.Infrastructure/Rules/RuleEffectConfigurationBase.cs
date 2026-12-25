using System.Text.Json;
using Hasana.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Rules;

/// <summary>Stores what an action does by name and the tasks it makes as JSON, and forgets anything it names that is removed.</summary>
internal abstract class RuleEffectConfigurationBase<TEffect> : IEntityTypeConfiguration<TEffect> where TEffect : RuleEffectBase
{
    public void Configure(EntityTypeBuilder<TEffect> builder)
    {
        builder.Property(action => action.Kind).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(action => action.Status).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(action => action.Date).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(action => action.CountedFrom).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(action => action.DayUnit).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(action => action.NewTasks).HasColumnType("jsonb")
            .HasConversion(tasks => JsonSerializer.Serialize(tasks, JsonSerializerOptions.Web), json => JsonSerializer.Deserialize<RuleNewTasks>(json, JsonSerializerOptions.Web));
        builder.HasOne(action => action.Section).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(action => action.Person).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(action => action.Team).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(action => action.Field).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(action => action.Option).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(action => action.Tag).WithMany().OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(action => action.Project).WithMany().OnDelete(DeleteBehavior.SetNull);
    }
}
