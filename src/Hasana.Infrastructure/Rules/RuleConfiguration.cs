using Hasana.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Rules;

/// <summary>Leaves out the Rules of a deleted project, stores what starts a Rule by name, and forgets a section that is removed.</summary>
internal sealed class RuleConfiguration : IEntityTypeConfiguration<Rule>
{
    /// <summary>The room for the name of a trigger's kind, choice or status.</summary>
    public const int MAX_CHOICE_LENGTH = 20;

    public void Configure(EntityTypeBuilder<Rule> builder)
    {
        builder.HasQueryFilter(rule => rule.Project != null!);
        builder.Property(rule => rule.TriggerKind).HasConversion<string>().HasMaxLength(MAX_CHOICE_LENGTH);
        builder.Property(rule => rule.TriggerChoice).HasConversion<string>().HasMaxLength(MAX_CHOICE_LENGTH);
        builder.Property(rule => rule.TriggerStatus).HasConversion<string>().HasMaxLength(MAX_CHOICE_LENGTH);
        builder.HasOne(rule => rule.TriggerSection).WithMany().OnDelete(DeleteBehavior.SetNull);
    }
}
