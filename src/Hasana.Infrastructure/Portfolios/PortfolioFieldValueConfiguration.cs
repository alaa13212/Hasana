using Hasana.Domain.Portfolios;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Portfolios;

/// <summary>Hides the values of items whose project is deleted.</summary>
internal sealed class PortfolioFieldValueConfiguration : IEntityTypeConfiguration<PortfolioFieldValue>
{
    public void Configure(EntityTypeBuilder<PortfolioFieldValue> builder) =>
        builder.HasQueryFilter(value => value.PortfolioItem.ProjectId == null || value.PortfolioItem.Project!.DeletedAt == null);
}
