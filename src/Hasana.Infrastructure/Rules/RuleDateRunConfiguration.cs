using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Rules;

/// <summary>Stores the date and unit by name, and deletes the runs with their Rule and task.</summary>
internal sealed class RuleDateRunConfiguration : IEntityTypeConfiguration<RuleDateRun>
{
    public void Configure(EntityTypeBuilder<RuleDateRun> builder)
    {
        builder.Property(run => run.Date).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.Property(run => run.Unit).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.HasOne<Rule>().WithMany().HasForeignKey(run => run.RuleId);
        builder.HasOne<TaskItem>().WithMany().HasForeignKey(run => run.TaskId);
    }
}
