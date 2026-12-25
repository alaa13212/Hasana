using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Rules;

/// <summary>Deletes the causes with their Rule, task and team.</summary>
internal sealed class RuleIntakeCauseConfiguration : IEntityTypeConfiguration<RuleIntakeCause>
{
    public void Configure(EntityTypeBuilder<RuleIntakeCause> builder)
    {
        builder.HasOne<Rule>().WithMany().HasForeignKey(cause => cause.RuleId);
        builder.HasOne<TaskItem>().WithMany().HasForeignKey(cause => cause.TaskId);
        builder.HasOne<Team>().WithMany().HasForeignKey(cause => cause.TeamId);
    }
}
