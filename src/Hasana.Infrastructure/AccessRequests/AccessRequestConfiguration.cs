using Hasana.Domain.AccessRequests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.AccessRequests;

/// <summary>
///     Stores an Access request's state as its name, asks for exactly one item, keeps one open request per requester and item, takes a request with its
///     project, and hides the requests for deleted projects and goals.
/// </summary>
internal sealed class AccessRequestConfiguration : IEntityTypeConfiguration<AccessRequest>
{
    private const int MAX_STATE_LENGTH = 20;
    private const string OPEN_FILTER = "state = 'Open'";

    public void Configure(EntityTypeBuilder<AccessRequest> builder)
    {
        builder.Property(request => request.State).HasConversion<string>().HasMaxLength(MAX_STATE_LENGTH);
        builder.ToTable(table => table.HasCheckConstraint("ck_access_requests_one_item", "num_nonnulls(project_id, portfolio_id, goal_id) = 1"));
        builder.HasIndex(request => new { request.RequesterId, request.ProjectId }).IsUnique().HasFilter(OPEN_FILTER + " AND project_id IS NOT NULL")
            .HasDatabaseName("ix_access_requests_open_project");
        builder.HasIndex(request => new { request.RequesterId, request.PortfolioId }).IsUnique().HasFilter(OPEN_FILTER + " AND portfolio_id IS NOT NULL")
            .HasDatabaseName("ix_access_requests_open_portfolio");
        builder.HasIndex(request => new { request.RequesterId, request.GoalId }).IsUnique().HasFilter(OPEN_FILTER + " AND goal_id IS NOT NULL")
            .HasDatabaseName("ix_access_requests_open_goal");
        builder.HasOne(request => request.Project).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasQueryFilter(request => (request.ProjectId == null || request.Project != null) && (request.GoalId == null || request.Goal != null));
    }
}
