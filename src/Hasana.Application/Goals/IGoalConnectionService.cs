using Hasana.Application.Refusals;
using Hasana.Domain.Goals;
using Hasana.RemoteService;

namespace Hasana.Application.Goals;

/// <summary>
///     What is connected to a goal: the goals under it, projects and portfolios, each with a weight. Whoever may change the goal connects, disconnects and reweights
///     items they may read, which grants nothing on an item, tells nobody and is kept in the goal's activity.
/// </summary>
[RemoteService]
public interface IGoalConnectionService
{
    /// <summary>What the goal is connected to that the caller may read; refuses with <see cref="Refusal.UnknownGoal" />.</summary>
    Task<GoalConnections> GetConnectionsAsync(long goalId, CancellationToken cancellationToken);

    /// <summary>
    ///     The items of <paramref name="kind" /> the caller may connect to the goal, by team, then by name: those they may read that are not connected to it, without
    ///     archived projects and goals that would close a circle. Refuses with <see cref="Refusal.UnknownGoal" /> and with <see cref="Refusal.GoalChangeNotAllowed" />.
    /// </summary>
    Task<IReadOnlyList<GoalItemChoice>> GetChoicesAsync(long goalId, GoalItemKind kind, CancellationToken cancellationToken);

    /// <summary>
    ///     Connects an item with a weight of 1; one connected already stays as it is. Refuses with <see cref="Refusal.UnknownGoal" />, with <see cref="Refusal.GoalChangeNotAllowed" />,
    ///     with <see cref="Refusal.UnknownProject" />, <see cref="Refusal.UnknownPortfolio" /> or <see cref="Refusal.UnknownGoal" /> for an item the caller may not read, and with
    ///     <see cref="Refusal.GoalCycle" /> for a goal that is this one or that it sits under at any depth.
    /// </summary>
    Task ConnectAsync(GoalItemForm form, CancellationToken cancellationToken);

    /// <summary>Disconnects an item, which stays as it is, under the same rules as <see cref="ConnectAsync" />; one that is not connected changes nothing.</summary>
    Task DisconnectAsync(GoalItemForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets the weight of a connected item, under the same rules as <see cref="ConnectAsync" />; refuses with <see cref="Refusal.InvalidGoalWeight" /> and with
    ///     <see cref="Refusal.GoalItemNotConnected" />.
    /// </summary>
    Task SetWeightAsync(GoalItemWeightForm form, CancellationToken cancellationToken);
}
