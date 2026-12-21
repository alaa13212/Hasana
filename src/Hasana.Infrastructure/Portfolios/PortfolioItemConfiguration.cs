using Hasana.Domain.Portfolios;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Portfolios;

/// <summary>Keeps each item one project or one nested portfolio, drops it with what it lists, and hides the items of deleted projects.</summary>
internal sealed class PortfolioItemConfiguration : IEntityTypeConfiguration<PortfolioItem>
{
    private const string ONE_ITEM_CONSTRAINT = "ck_portfolio_items_one_item";

    public void Configure(EntityTypeBuilder<PortfolioItem> builder)
    {
        builder.HasQueryFilter(item => item.ProjectId == null || item.Project!.DeletedAt == null);
        builder.ToTable(table => table.HasCheckConstraint(ONE_ITEM_CONSTRAINT, "(project_id IS NULL) <> (nested_portfolio_id IS NULL)"));
        builder.HasOne(item => item.Project).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(item => item.NestedPortfolio).WithMany(portfolio => portfolio.Listings).OnDelete(DeleteBehavior.Cascade);
    }
}
