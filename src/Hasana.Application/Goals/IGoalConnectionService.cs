using Hasana.Application.Refusals;
using Hasana.Domain.Goals;
using Hasana.RemoteService;

namespace Hasana.Application.Goals;

/// <summary>
///     What is connected to a goal: the goals under it, projects and portfolios, each with a weight. Whoever may change the goal connects, disconnects and reweights
///     items they may read, which grants nothing on an item, tells nobody and is kept in the goal's activity. A closed
///     goal keeps its items and their weights as they are, and a change of them is refused with <see cref="Refusal.GoalClosed" />.
/// </summary>
[RemoteService]
public interface IGoalConnectionService
{
    /// <summary>What the goal is connected to that the caller may read, with how far each sub-goal is and what counts towards the goal; refuses with <see cref="Refusal.UnknownGoal" />.</summary>
    Task<GoalConnections> GetConnectionsAsync(long goalId, CancellationToken cancellationToken);

    /// <summary>
    ///     The items of <paramref name="kind" /> the caller may connect to the goal, by team, then by name: those they may read that are not connected to it, without
    ///     archived projects and goals that would close a circle. Refuses with <see cref="Refusal.UnknownGoal" />, with <see cref="Refusal.GoalChangeNotAllowed" /> and with
    ///     <see cref="Refusal.UnknownGoalItemKind" />.
    /// </summary>
    Task<IReadOnlyList<GoalItemChoice>> GetChoicesAsync(long goalId, GoalItemKind kind, CancellationToken cancellationToken);

    /// <summary>
    ///     Connects an item with a weight of 1; one connected already stays as it is. Refuses with <see cref="Refusal.GoalChangeNotAllowed" />, <see cref="Refusal.GoalChangeNotForAgents" />, <see cref="Refusal.UnknownGoalItemKind" />,
    ///     with <see cref="Refusal.UnknownGoal" />, <see cref="Refusal.UnknownProject" /> or <see cref="Refusal.UnknownPortfolio" /> for what the caller may not read, with <see cref="Refusal.GoalCycle" /> for a goal that is this one or
    ///     that it sits under at any depth, and with <see cref="Refusal.GoalNotConnectable" /> instead when every such way up passes a goal the caller may not read.
    /// </summary>
    Task ConnectAsync(GoalItemForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Disconnects an item, which stays as it is, refusing as <see cref="ConnectAsync" /> does but never with <see cref="Refusal.GoalCycle" /> or
    ///     <see cref="Refusal.GoalNotConnectable" />; one that is not connected changes nothing.
    /// </summary>
    Task DisconnectAsync(GoalItemForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets the weight of a connected item; refuses as <see cref="DisconnectAsync" /> does, with <see cref="Refusal.InvalidGoalWeight" /> and with
    ///     <see cref="Refusal.GoalItemNotConnected" />.
    /// </summary>
    Task SetWeightAsync(GoalItemWeightForm form, CancellationToken cancellationToken);
}
