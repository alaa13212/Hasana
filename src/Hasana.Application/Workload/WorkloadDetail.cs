using Hasana.Domain.Capacity;

namespace Hasana.Application.Workload;

/// <summary>
///     A team's or a portfolio's Workload, named after it: what it is measured in, the first day of each week shown and of the current week, the
///     organisation's work week, and its groups: for a team, the team and every team below it in tree order; for a portfolio, each team its rows are
///     assigned in, by name.
/// </summary>
public sealed record WorkloadDetail(WorkloadScope Scope, string Name, WeeklyCapacityMeasure Measure, IReadOnlyList<DateOnly> WeekStarts, DateOnly CurrentWeek, IReadOnlyList<DayOfWeek> WorkWeek, IReadOnlyList<WorkloadGroup> Groups)
{
    /// <summary>The group of the team with <paramref name="teamId" />; null when the Workload does not show it.</summary>
    public WorkloadGroup? GroupOf(long teamId) => Groups.FirstOrDefault(group => group.TeamId == teamId);

    /// <summary>The member on the row of <paramref name="seat" />; null when the Workload shows no such row.</summary>
    public WorkloadMember? MemberAt(WorkloadSeat seat) => GroupOf(seat.TeamId)?.Members.FirstOrDefault(member => member.Person.Id == seat.PersonId);
}
