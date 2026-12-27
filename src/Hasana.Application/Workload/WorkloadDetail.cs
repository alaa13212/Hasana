using Hasana.Domain.Calendar;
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

    /// <summary>The Workload once <paramref name="move" /> is made, the load of its weeks counted on <paramref name="calendar" />; a task that spans none of the weeks shown any more leaves it.</summary>
    public WorkloadDetail With(WorkloadMoveForm move, WorkingCalendar calendar)
    {
        WorkloadGroup? group = Groups.FirstOrDefault(own => TasksOf(own).Any(task => task.TaskId == move.TaskId));
        if (group is null)
            return this;

        WorkloadTask moved = TasksOf(group).First(task => task.TaskId == move.TaskId).By(move.Days);
        WorkloadSeat? seat = move.Seat ?? group.Members.Where(member => member.Tasks.Any(task => task.TaskId == move.TaskId)).Select(member => new WorkloadSeat(group.TeamId, member.Person.Id)).FirstOrDefault();
        bool isShown = moved.StartDate <= WorkingCalendar.EndOfWeek(WeekStarts[^1]) && moved.DueDate >= WeekStarts[0];
        WorkloadWeekLoads loads = new(calendar, Measure);
        return this with { Groups = Groups.Select(own => WithTask(Without(own))).ToList() };

        WorkloadGroup Without(WorkloadGroup own) => own.Changing(member => member.Without(move.TaskId, loads))
            .Holding(own.Intake?.WithTasks(own.Intake.Tasks.Where(task => task.TaskId != move.TaskId).ToList()));

        WorkloadGroup WithTask(WorkloadGroup own)
        {
            if (!isShown)
                return own;

            if (seat is null)
                return own.TeamId == group.TeamId ? own.Holding(own.Intake?.WithTasks(WorkloadTask.InOrder([.. own.Intake.Tasks, moved]))) : own;

            return own.TeamId == seat.TeamId ? own.Changing(member => member.Person.Id == seat.PersonId ? member.With(moved, loads) : member) : own;
        }
    }

    private static IEnumerable<WorkloadTask> TasksOf(WorkloadGroup group) => group.Members.SelectMany(member => member.Tasks).Concat(group.Intake?.Tasks ?? []);
}
