using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Rules;

/// <summary>Stores the date by name, and deletes the causes with their Rule and task.</summary>
internal sealed class RuleDateCauseConfiguration : IEntityTypeConfiguration<RuleDateCause>
{
    public void Configure(EntityTypeBuilder<RuleDateCause> builder)
    {
        builder.Property(cause => cause.Date).HasConversion<string>().HasMaxLength(RuleConfiguration.MAX_CHOICE_LENGTH);
        builder.HasOne<Rule>().WithMany().HasForeignKey(cause => cause.RuleId);
        builder.HasOne<TaskItem>().WithMany().HasForeignKey(cause => cause.TaskId);
    }
}
