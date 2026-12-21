using Hasana.Domain.Portfolios;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Portfolios;

/// <summary>Hides the items of deleted projects.</summary>
internal sealed class PortfolioItemConfiguration : IEntityTypeConfiguration<PortfolioItem>
{
    public void Configure(EntityTypeBuilder<PortfolioItem> builder) => builder.HasQueryFilter(item => item.Project.DeletedAt == null);
}
