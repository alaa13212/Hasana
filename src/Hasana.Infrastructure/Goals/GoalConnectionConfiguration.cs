using Hasana.Domain.Goals;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Goals;

/// <summary>Keeps each connection one sub-goal, project or portfolio, drops it with what it connects, and hides the connections of deleted goals and projects.</summary>
internal sealed class GoalConnectionConfiguration : IEntityTypeConfiguration<GoalConnection>
{
    private const string ONE_ITEM_CONSTRAINT = "ck_goal_connections_one_item";

    public void Configure(EntityTypeBuilder<GoalConnection> builder)
    {
        builder.HasQueryFilter(connection => connection.Goal.DeletedAt == null && (connection.SubgoalId == null || connection.Subgoal != null) && (connection.ProjectId == null || connection.Project != null));
        builder.ToTable(table => table.HasCheckConstraint(ONE_ITEM_CONSTRAINT, "num_nonnulls(subgoal_id, project_id, portfolio_id) = 1"));
        builder.HasOne(connection => connection.Goal).WithMany();
        builder.HasOne(connection => connection.Subgoal).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(connection => connection.Project).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(connection => connection.Portfolio).WithMany().OnDelete(DeleteBehavior.Cascade);
    }
}
