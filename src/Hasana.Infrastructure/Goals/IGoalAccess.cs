using Hasana.Application.AccessRequests;
using Hasana.Application.Refusals;
using Hasana.Domain.Goals;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Goals;

/// <summary>What a person may do with goals.</summary>
internal interface IGoalAccess
{
    /// <summary>The goal with <paramref name="goalId" /> with its team and owner, untracked; refuses with <see cref="Refusal.UnknownGoal" /> unless it exists and the caller may read it.</summary>
    Task<Goal> RequireReadAsync(long goalId, CancellationToken cancellationToken);

    /// <summary>What the person with <paramref name="personId" /> may do as their teams stand.</summary>
    Task<GoalRights> ReadRightsAsync(long personId, CancellationToken cancellationToken);

    /// <summary>Whether the caller may change goals of the team with <paramref name="teamId" />, or Organisation goals when it is null; an agent may change none.</summary>
    Task<bool> CanChangeAsync(long? teamId, CancellationToken cancellationToken);

    /// <summary>Refuses, as <see cref="ChangeAsync" /> does, a caller who may not change the goal with <paramref name="goalId" />.</summary>
    Task RequireChangeAsync(long goalId, CancellationToken cancellationToken);

    /// <summary>
    ///     Runs <paramref name="change" /> on the goal with <paramref name="goalId" />, tracked, while holding its row, then saves; refuses as <see cref="RequireReadAsync" />
    ///     does and with <see cref="Refusal.GoalChangeNotAllowed" /> or <see cref="Refusal.GoalChangeNotForAgents" /> unless <see cref="CanChangeAsync" />.
    /// </summary>
    Task ChangeAsync(long goalId, Func<Goal, Task> change, CancellationToken cancellationToken);

    /// <summary>Whether the caller may set the values of <paramref name="goal" />: as whoever may change it, or as the owner of an Organisation goal; an agent may set none.</summary>
    Task<bool> CanSetValuesAsync(Goal goal, CancellationToken cancellationToken);

    /// <summary>As <see cref="ChangeAsync" />, for a change of the goal's values: refuses with <see cref="Refusal.GoalValueNotAllowed" /> unless <see cref="CanSetValuesAsync" />.</summary>
    Task ChangeValuesAsync(long goalId, Func<Goal, Task> change, CancellationToken cancellationToken);

    /// <summary>Refuses an agent with <see cref="Refusal.GoalChangeNotForAgents" />.</summary>
    void RefuseAgents();

    /// <summary>The projects, portfolios and goals connected to the goal with <paramref name="goalId" /> that <paramref name="scope" /> may not read.</summary>
    IQueryable<HiddenListing> HiddenItemsOf(long goalId, ReadScope scope);
}
