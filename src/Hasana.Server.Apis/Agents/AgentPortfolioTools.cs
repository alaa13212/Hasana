using System.ComponentModel;
using Hasana.Application.Agents;
using Hasana.Application.Portfolios;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Agents;

/// <summary>The tools that read portfolios, change the projects and portfolios they list and set their Portfolio field values, each as the agent's person could in the app; creating and setting up portfolios is left to people.</summary>
[McpServerToolType]
internal sealed class AgentPortfolioTools(IPortfolioService portfolios, IAgentWriter writer)
{
    [McpServerTool(Name = "list_portfolios", Title = "List portfolios", ReadOnly = true, UseStructuredContent = true)]
    [Description("The portfolios you may read, by name, each with its owning team and visibility.")]
    public async Task<AgentPage<PortfolioSummary>> ListPortfoliosAsync(CancellationToken cancellationToken) => new(await portfolios.GetPortfoliosAsync(cancellationToken));

    [McpServerTool(Name = "get_portfolio", Title = "Get a portfolio", ReadOnly = true, UseStructuredContent = true)]
    [Description("A portfolio with its owning team, visibility, Portfolio members, and the nested portfolios and projects in it you may read, each in the order they were added, " +
                 "with hiddenItemCount, how many of its items you may not read. Each nested portfolio has its rollup: how many projects you may read in it and in the portfolios " +
                 "you may read below it, at any depth and each once, last said they are on track, at risk and off track, and the latest Target finish among them. " +
                 "Each project has its headline: a Delivery project its task progress (subtasks not counted), latest Status update and Target finish, late when passed while open; " +
                 "a Backlog its open tasks, how many it completed in the last windowDays days and the age in days of its oldest open task. Its facts add the Project owner, " +
                 "milestones reached and the next one, late tasks, when its latest Status update was posted, its start date and tasks waiting in Intake, whichever columns people see. " +
                 "fields lists the Portfolio fields with the options of a Dropdown, and each row's values gives its value for them by fieldId; itemId names the row to update_portfolio. " +
                 "goals lists the goals you may read that the portfolio is connected to, each with its status and how far it is, and each row's goals those of its project or portfolio; get_goal reads one.")]
    public Task<PortfolioDetail> GetPortfolioAsync([Description("The portfolio's id.")] long portfolioId, CancellationToken cancellationToken) =>
        portfolios.GetPortfolioAsync(portfolioId, cancellationToken);

    [McpServerTool(Name = "update_portfolio", Title = "Change a portfolio")]
    [Description("Adds projects and nested portfolios to a portfolio and removes them, each one you may read. Listing one grants nothing on it and changes nothing of it. " +
                 "A portfolio may sit in many portfolios but never inside itself at any depth. Also sets Portfolio field values. Each list takes at most 100 entries in one call. All of it is done or none. " +
                 "Needs the right to change the portfolio: working on the owning team's projects.")]
    public Task UpdatePortfolioAsync(
        [Description("The portfolio and the projects and portfolios to add and remove, if any.")] PortfolioItemsForm change,
        CancellationToken cancellationToken,
        [Description("Values to set: each a row's itemId, a fieldId, and text, number or option by the field's kind; none of the three clears the value.")]
        IReadOnlyList<AgentPortfolioFieldChange>? fieldValues = null) =>
        writer.UpdatePortfolioAsync(change, fieldValues ?? [], cancellationToken);
}
