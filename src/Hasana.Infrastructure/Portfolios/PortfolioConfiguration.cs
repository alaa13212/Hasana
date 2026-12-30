using Hasana.Domain.Portfolios;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Portfolios;

/// <summary>Stores <see cref="Portfolio.Visibility" /> as its name, and ungroups a portfolio whose <see cref="Portfolio.GroupFieldId" /> names a field that is deleted.</summary>
internal sealed class PortfolioConfiguration : IEntityTypeConfiguration<Portfolio>
{
    private const int MAX_ENUM_NAME_LENGTH = 20;

    public void Configure(EntityTypeBuilder<Portfolio> builder)
    {
        builder.Property(portfolio => portfolio.Visibility).HasConversion<string>().HasMaxLength(MAX_ENUM_NAME_LENGTH);
        builder.HasOne<PortfolioField>().WithMany().HasForeignKey(portfolio => portfolio.GroupFieldId).OnDelete(DeleteBehavior.SetNull);
    }
}
