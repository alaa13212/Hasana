using System.ComponentModel;
using Hasana.Application.Agents;
using Hasana.Application.Portfolios;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Agents;

/// <summary>The tools that read portfolios and change the projects and portfolios they list, each as the agent's person could in the app; creating and setting up portfolios is left to people.</summary>
[McpServerToolType]
internal sealed class AgentPortfolioTools(IPortfolioService portfolios)
{
    [McpServerTool(Name = "list_portfolios", Title = "List portfolios", ReadOnly = true, UseStructuredContent = true)]
    [Description("The portfolios you may read, by name, each with its owning team and visibility.")]
    public async Task<AgentPage<PortfolioSummary>> ListPortfoliosAsync(CancellationToken cancellationToken) => new(await portfolios.GetPortfoliosAsync(cancellationToken));

    [McpServerTool(Name = "get_portfolio", Title = "Get a portfolio", ReadOnly = true, UseStructuredContent = true)]
    [Description("A portfolio with its owning team, visibility, Portfolio members, and the nested portfolios and projects in it you may read, each in the order they were added, " +
                 "with hiddenItemCount, how many of its items you may not read. Each nested portfolio has its rollup: how many projects you may read in it and in the portfolios " +
                 "you may read below it, at any depth and each once, last said they are on track, at risk and off track, and the latest Target finish among them. " +
                 "Each project has its headline: a Delivery project its task progress (subtasks not counted), latest Status update and Target finish, late when passed while open; " +
                 "a Backlog its open tasks, how many it completed in the last windowDays days and the age in days of its oldest open task.")]
    public Task<PortfolioDetail> GetPortfolioAsync([Description("The portfolio's id.")] long portfolioId, CancellationToken cancellationToken) =>
        portfolios.GetPortfolioAsync(portfolioId, cancellationToken);

    [McpServerTool(Name = "update_portfolio", Title = "Change what a portfolio lists")]
    [Description("Adds projects and nested portfolios to a portfolio and removes them, each one you may read. Listing one grants nothing on it and changes nothing of it. " +
                 "A portfolio may sit in many portfolios but never inside itself at any depth. Needs the right to change the portfolio: working on the owning team's projects.")]
    public Task UpdatePortfolioAsync(PortfolioItemsForm change, CancellationToken cancellationToken) => portfolios.ChangeItemsAsync(change, cancellationToken);
}
