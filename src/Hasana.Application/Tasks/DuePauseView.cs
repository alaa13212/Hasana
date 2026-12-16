using Hasana.Application.Decisions;
using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.Teams;
using Hasana.Domain.Calendar;

namespace Hasana.Application.Tasks;

/// <summary>A task's paused Due date as its pane shows it: how late the work was when submitted and who has been waited on for how long.</summary>
/// <param name="LateDays">The working days past the Due date on submission, 0 when in time; null when the task has no Due date.</param>
/// <param name="WaitedDays">The working days since the pause began.</param>
public sealed record DuePauseView(int? LateDays, int WaitedDays, IReadOnlyList<PersonSummary> People, IReadOnlyList<TeamSummary> Teams)
{
    public static DuePauseView From(DuePauseFacts facts)
    {
        WorkingCalendar calendar = facts.Calendar;
        DateOnly paused = calendar.DayOf(facts.PausedAt);
        int? late = facts.DueDate is not { } due ? null : paused > due ? Math.Max(1, calendar.WorkingDaysBetween(due, paused)) : 0;
        List<DeliverableView> waiting = (facts.Review?.Deliverables ?? []).Where(deliverable => deliverable is { IsOptional: false, IsPending: true }).ToList();
        List<DecisionRoundView> asked = facts.Decisions.Where(decision => decision.IsWaiting).Select(decision => decision.Rounds[^1]).ToList();
        return new DuePauseView(late, calendar.WorkingDaysBetween(paused, calendar.Today),
            waiting.SelectMany(deliverable => deliverable.WaitingOn).Concat(asked.Select(round => round.Decider).OfType<PersonSummary>()).DistinctBy(person => person.Id).ToList(),
            waiting.Select(deliverable => deliverable.Team).Concat(asked.Select(round => round.Team)).OfType<TeamSummary>().DistinctBy(team => team.Id).ToList());
    }
}
