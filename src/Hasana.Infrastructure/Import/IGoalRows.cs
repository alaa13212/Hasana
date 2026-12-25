using Hasana.Application.Import;
using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>The goals a finished crawl brought and the Goal team rows of the mapping.</summary>
internal interface IGoalRows
{
    /// <summary>
    ///     Makes the goals those the crawl read, with what is connected to them, and the Goal team rows those of the Asana teams they belong to, keeping the teams chosen; a goal whose connections Asana
    ///     refused keeps those it had, and while Asana refuses the list of goals every row stays. The caller saves.
    /// </summary>
    Task SyncAsync(CancellationToken cancellationToken);

    /// <summary>The Goal team rows <paramref name="rows" />, in their order, with the team each goes to: the one chosen, else the one its Asana team became.</summary>
    Task<IReadOnlyList<GoalTeam>> ReadAsync(IQueryable<AsanaGoalTeam> rows, CancellationToken cancellationToken);

    /// <summary>
    ///     The goals the load <paramref name="form" /> asks for brings in, by name. A trial takes those one of its projects or of the <paramref name="portfolios" /> it brings in is connected to, and
    ///     every goal above those; a bulk import every one and a later import none.
    /// </summary>
    Task<IReadOnlyList<ChosenGoal>> ChooseAsync(ImportLoadForm form, IReadOnlyList<PortfolioTeam> portfolios, CancellationToken cancellationToken);
}
