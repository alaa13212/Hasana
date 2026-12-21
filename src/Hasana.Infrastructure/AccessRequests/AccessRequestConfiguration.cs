using Hasana.Domain.AccessRequests;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.AccessRequests;

/// <summary>
///     Stores an Access request's state as its name, asks for exactly one item, keeps one open request per requester and item, takes a request with its
///     project, and hides the requests for deleted projects.
/// </summary>
internal sealed class AccessRequestConfiguration : IEntityTypeConfiguration<AccessRequest>
{
    private const int MAX_STATE_LENGTH = 20;
    private const string OPEN_FILTER = "state = 'Open'";

    public void Configure(EntityTypeBuilder<AccessRequest> builder)
    {
        builder.Property(request => request.State).HasConversion<string>().HasMaxLength(MAX_STATE_LENGTH);
        builder.ToTable(table => table.HasCheckConstraint("ck_access_requests_one_item", "(project_id IS NULL) <> (portfolio_id IS NULL)"));
        builder.HasIndex(request => new { request.RequesterId, request.ProjectId }).IsUnique().HasFilter(OPEN_FILTER + " AND project_id IS NOT NULL")
            .HasDatabaseName("ix_access_requests_open_project");
        builder.HasIndex(request => new { request.RequesterId, request.PortfolioId }).IsUnique().HasFilter(OPEN_FILTER + " AND portfolio_id IS NOT NULL")
            .HasDatabaseName("ix_access_requests_open_portfolio");
        builder.HasOne(request => request.Project).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasQueryFilter(request => request.ProjectId == null || request.Project != null);
    }
}
