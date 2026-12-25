using Hasana.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Rules;

/// <summary>Leaves out the Rules of a deleted project, and stores what starts a Rule and how far it works by name.</summary>
internal sealed class RuleConfiguration : IEntityTypeConfiguration<Rule>
{
    /// <summary>The room for the name of a trigger's kind, choice, status, date or unit.</summary>
    public const int MAX_CHOICE_LENGTH = 20;

    public void Configure(EntityTypeBuilder<Rule> builder)
    {
        builder.HasQueryFilter(rule => rule.Project != null!);
        builder.Property(rule => rule.TriggerKind).HasConversion<string>().HasMaxLength(MAX_CHOICE_LENGTH);
        builder.Property(rule => rule.TriggerChoice).HasConversion<string>().HasMaxLength(MAX_CHOICE_LENGTH);
        builder.Property(rule => rule.TriggerStatus).HasConversion<string>().HasMaxLength(MAX_CHOICE_LENGTH);
        builder.Property(rule => rule.TriggerDate).HasConversion<string>().HasMaxLength(MAX_CHOICE_LENGTH);
        builder.Property(rule => rule.TriggerDayUnit).HasConversion<string>().HasMaxLength(MAX_CHOICE_LENGTH);
        builder.Property(rule => rule.Health).HasConversion<string>().HasMaxLength(MAX_CHOICE_LENGTH);
        builder.HasOne(rule => rule.SavedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
