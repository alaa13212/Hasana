using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Portfolios;

/// <summary>
///     Portfolios: a team's lead or a lead above creates one for the team, whoever works on the team's projects changes it, and whoever may read it reads
///     the projects and nested portfolios in it they may read. Listing a project or portfolio grants nothing on it and changes nothing of it, and nothing of a
///     portfolio is recorded in any activity.
/// </summary>
[RemoteService]
public interface IPortfolioService
{
    /// <summary>Every portfolio the caller may read, ordered by name, with its rollup and whether the caller has to do with it.</summary>
    Task<IReadOnlyList<PortfolioSummary>> GetPortfoliosAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Creates a portfolio owned by a team and answers its id; refuses with <see cref="Refusal.UnknownTeam" />, with <see cref="Refusal.TeamRetired" />, with <see cref="Refusal.PortfolioCreationNotAllowed" />
    ///     unless the caller leads the team or a team above it, and with <see cref="Refusal.UnknownPerson" /> for a member who is not active. Each member is told.
    /// </summary>
    Task<long> CreatePortfolioAsync(NewPortfolioForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     A portfolio with the portfolios nested in it and the projects in it the caller may read, each in the order the portfolio lists them, each nested portfolio
    ///     with its rollup and each project with what the table's columns say, its Portfolio fields and the one it opens grouped by, how many items the caller may not read, and the goals the caller may read that it
    ///     and each item in it are connected to; refuses with <see cref="Refusal.UnknownPortfolio" />.
    /// </summary>
    Task<PortfolioDetail> GetPortfolioAsync(long portfolioId, CancellationToken cancellationToken);

    /// <summary>
    ///     The dated Milestones the caller may read of the projects the portfolio lists itself, by date; refuses with <see cref="Refusal.UnknownPortfolio" />.
    /// </summary>
    Task<IReadOnlyList<PortfolioMilestone>> GetMilestonesAsync(long portfolioId, CancellationToken cancellationToken);

    /// <summary>A portfolio as a list of portfolios shows it; refuses with <see cref="Refusal.UnknownPortfolio" />.</summary>
    Task<PortfolioSummary> GetPortfolioSummaryAsync(long portfolioId, CancellationToken cancellationToken);

    /// <summary>
    ///     Adds and removes projects and nested portfolios the caller may read; refuses with <see cref="Refusal.UnknownPortfolio" />, with <see cref="Refusal.UnknownProject" />,
    ///     with <see cref="Refusal.PortfolioChangeNotAllowed" /> unless the caller works on the owning team's projects, and with <see cref="Refusal.PortfolioCycle" />
    ///     for a portfolio that is this one or lists it at any depth. Adding an item listed already, or removing one not listed, changes nothing.
    /// </summary>
    Task ChangeItemsAsync(PortfolioItemsForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Moves an item to another place in the portfolio, under the same rule as <see cref="ChangeItemsAsync" />; refuses with
    ///     <see cref="Refusal.PortfolioItemNotListed" /> for an item, or one to go before, that the portfolio does not list.
    /// </summary>
    Task MoveItemAsync(MovePortfolioItemForm form, CancellationToken cancellationToken);

    /// <summary>Renames a portfolio, under the same rule as <see cref="ChangeItemsAsync" />.</summary>
    Task RenameAsync(PortfolioNameForm form, CancellationToken cancellationToken);

    /// <summary>Shows a column in the portfolio's table for everyone, or hides it, under the same rule as <see cref="ChangeItemsAsync" />.</summary>
    Task SetColumnShownAsync(PortfolioColumnForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Saves the Dropdown field a portfolio's items are grouped by when anyone opens it, or none, under the same rule as <see cref="ChangeItemsAsync" />; refuses
    ///     with <see cref="Refusal.UnknownField" /> for a field that is not a Dropdown of the portfolio.
    /// </summary>
    Task SetGroupingAsync(PortfolioGroupingForm form, CancellationToken cancellationToken);

    /// <summary>Makes a portfolio Public or Private, under the same rule as <see cref="ChangeItemsAsync" />.</summary>
    Task SetVisibilityAsync(PortfolioVisibilityForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Adds a Portfolio member, who is told; adding someone already added changes nothing. Under the same rule as <see cref="ChangeItemsAsync" />; refuses with
    ///     <see cref="Refusal.UnknownPerson" /> for a person who is not active.
    /// </summary>
    Task AddMemberAsync(PortfolioMemberForm form, CancellationToken cancellationToken);

    /// <summary>Removes a Portfolio member, under the same rule as <see cref="ChangeItemsAsync" />.</summary>
    Task RemoveMemberAsync(PortfolioMemberForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Deletes a portfolio for good, leaving the projects it listed as they are; refuses with <see cref="Refusal.UnknownPortfolio" /> and with
    ///     <see cref="Refusal.PortfolioDeleteNotAllowed" /> unless the caller leads the owning team or a team above it, or is a workspace admin.
    /// </summary>
    Task DeletePortfolioAsync(long portfolioId, CancellationToken cancellationToken);
}
