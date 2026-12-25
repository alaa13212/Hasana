using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Import;

/// <summary>
///     The mapping of the crawled Asana projects to Hasana teams and kinds of project, of the crawled portfolios and goals to teams, and of the Asana users to people. Workspace admins read and change all of it; a lead reads,
///     signs off and changes the kind of only the rows they may sign.
/// </summary>
[RemoteService]
public interface IAsanaMappingService
{
    /// <summary>
    ///     The caller's rows; refuses with <see cref="Refusal.NotWorkspaceAdmin" /> unless the caller is a workspace admin, a team lead, or someone who signed a row,
    ///     whom it shows no rows while none await them.
    /// </summary>
    Task<AsanaMappingView> GetAsync(AsanaMappingQuery query, CancellationToken cancellationToken);

    /// <summary>Sends a project to another team, which clears its sign-off and tells the new signers; workspace admins only. Refuses with <see cref="Refusal.UnknownTeam" /> and <see cref="Refusal.TeamRetired" />.</summary>
    Task<AsanaMappingView> ChangeTeamAsync(ProjectTeamChoice choice, CancellationToken cancellationToken);

    /// <summary>
    ///     Sends a portfolio to a team, which it then goes to whatever team its projects go to; workspace admins only. Refuses with <see cref="Refusal.UnknownPortfolio" />, also for one
    ///     archived in Asana, <see cref="Refusal.UnknownTeam" />, <see cref="Refusal.TeamRetired" /> and, while a load runs, <see cref="Refusal.ImportRunning" />.
    /// </summary>
    Task<AsanaMappingView> ChangePortfolioTeamAsync(PortfolioTeamChoice choice, CancellationToken cancellationToken);

    /// <summary>
    ///     Sends the goals of a Goal team row to a team; workspace admins only. Refuses with <see cref="Refusal.UnknownAsanaTeam" />, <see cref="Refusal.UnknownTeam" />, <see cref="Refusal.TeamRetired" /> and, while a load runs,
    ///     <see cref="Refusal.ImportRunning" />.
    /// </summary>
    Task<AsanaMappingView> ChangeGoalTeamAsync(GoalTeamChoice choice, CancellationToken cancellationToken);

    /// <summary>
    ///     Changes the kind of project a project arrives as, which clears its sign-off unless the caller signs the row; workspace admins and the row's signers only. Refuses with
    ///     <see cref="Refusal.NotMappingSigner" /> for anyone else and with <see cref="Refusal.UnknownProjectKind" />.
    /// </summary>
    Task<AsanaMappingView> ChangeKindAsync(ProjectKindChoice choice, CancellationToken cancellationToken);

    /// <summary>Signs a row off; refuses with <see cref="Refusal.NotMappingSigner" /> unless the caller may sign it, and with <see cref="Refusal.ProjectHasNoTeam" /> while it has no team.</summary>
    Task<AsanaMappingView> SignOffAsync(ProjectSignOff signOff, CancellationToken cancellationToken);

    /// <summary>Sends a row back with a note and tells the workspace admins; refuses as <see cref="SignOffAsync" /> does.</summary>
    Task<AsanaMappingView> SendBackAsync(ProjectSendBack sendBack, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes an empty top-level team named as an unmatched Asana team and sends the projects of that Asana team that have no team to it; workspace admins
    ///     only. Refuses with <see cref="Refusal.UnknownAsanaTeam" /> when none is unmatched.
    /// </summary>
    Task<AsanaMappingView> CreateTeamAsync(NewMappedTeamForm form, CancellationToken cancellationToken);

    /// <summary>Changes how an Asana user arrives; workspace admins only. Refuses with <see cref="Refusal.AsanaUserArrivalFixed" /> for one who has no email or joins a person.</summary>
    Task<AsanaMappingView> ChooseArrivalAsync(UserArrivalChoice choice, CancellationToken cancellationToken);
}
