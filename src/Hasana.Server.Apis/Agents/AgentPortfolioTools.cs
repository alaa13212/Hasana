using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;
using Hasana.Application.Portfolios;

namespace Hasana.Server.Apis.Agents;

internal sealed class AgentPortfolioTools(IPortfolioService portfolios, IAgentWriter writer) : IAgentPortfolioTools
{
    public async Task<AgentPage<PortfolioSummary>> ListPortfoliosAsync(CancellationToken cancellationToken) => new(await portfolios.GetPortfoliosAsync(cancellationToken));

    public Task<PortfolioDetail> GetPortfolioAsync(long portfolioId, CancellationToken cancellationToken) =>
        portfolios.GetPortfolioAsync(portfolioId, cancellationToken);

    public Task UpdatePortfolioAsync(PortfolioItemsForm change, CancellationToken cancellationToken, IReadOnlyList<AgentPortfolioFieldChange>? fieldValues) =>
        writer.UpdatePortfolioAsync(change, fieldValues ?? [], cancellationToken);
}
