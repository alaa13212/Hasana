using Hasana.Domain.Rules;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Rules;

/// <summary>Has each Rule belong to a project, a team or a person, leaves out those of a deleted project, and stores what starts a Rule and how far it works by name, and its Branches as JSON.</summary>
internal sealed class RuleConfiguration : IEntityTypeConfiguration<Rule>
{
    /// <summary>The room for the name of a trigger's kind, choice, status, date or unit.</summary>
    public const int MAX_CHOICE_LENGTH = 20;

    private const string ONE_HOLDER = "ck_rules_one_holder";

    public void Configure(EntityTypeBuilder<Rule> builder)
    {
        builder.HasQueryFilter(rule => rule.TeamId != null || rule.PersonId != null || rule.Project != null);
        builder.ToTable(table => table.HasCheckConstraint(ONE_HOLDER, "num_nonnulls(project_id, team_id, person_id) = 1"));
        builder.HasOne(rule => rule.Project).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(rule => rule.Team).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(rule => rule.Person).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.Property(rule => rule.TriggerKind).HasConversion<string>().HasMaxLength(MAX_CHOICE_LENGTH);
        builder.Property(rule => rule.TriggerChoice).HasConversion<string>().HasMaxLength(MAX_CHOICE_LENGTH);
        builder.Property(rule => rule.TriggerStatus).HasConversion<string>().HasMaxLength(MAX_CHOICE_LENGTH);
        builder.Property(rule => rule.TriggerDate).HasConversion<string>().HasMaxLength(MAX_CHOICE_LENGTH);
        builder.Property(rule => rule.TriggerDayUnit).HasConversion<string>().HasMaxLength(MAX_CHOICE_LENGTH);
        builder.Property(rule => rule.Health).HasConversion<string>().HasMaxLength(MAX_CHOICE_LENGTH);
        builder.Property(rule => rule.Branches).IsStoredAsJson();
        builder.HasOne(rule => rule.SavedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
