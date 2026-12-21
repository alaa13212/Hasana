using Hasana.Application.Portfolios;
using Hasana.Domain.Portfolios;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Portfolios;

internal sealed class PortfolioFieldReader(HasanaDbContext db) : IPortfolioFieldReader
{
    public async Task<IReadOnlyList<PortfolioFieldSummary>> ReadAsync(long portfolioId, CancellationToken cancellationToken)
    {
        List<PortfolioField> fields = await db.PortfolioFields.AsNoTracking().Where(field => field.PortfolioId == portfolioId).WithOptions<PortfolioField, PortfolioFieldOption>()
            .OrderBy(field => field.Position).ThenBy(field => field.Id).ToListAsync(cancellationToken);
        return fields.Select(PortfolioFieldSummary.From).ToList();
    }
}
