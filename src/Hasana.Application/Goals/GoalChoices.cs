namespace Hasana.Application.Goals;

/// <summary>What making a goal needs: whether the caller may make an Organisation goal, and what picking a period needs.</summary>
public sealed record GoalChoices(bool CanMakeOrganisationGoals, GoalCalendar Calendar);
