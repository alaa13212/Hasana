using Hasana.Application.Decisions;
using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.Teams;
using Hasana.Domain.Calendar;

namespace Hasana.Application.Tasks;

/// <summary>A paused Due date: how late it was as the pause began and who has been waited on for how long.</summary>
/// <param name="LateDays">Working days past the Due date as the pause began; 0 in time, null without a date.</param>
/// <param name="IsSubmitted">Whether a Work review, not only a Decision request, is waited on.</param>
public sealed record DuePauseView(int? LateDays, bool IsSubmitted, int WaitedDays, IReadOnlyList<PersonSummary> People, IReadOnlyList<TeamSummary> Teams)
{
    /// <summary>The GitHub names waited on for pull requests.</summary>
    public IReadOnlyList<string> GitHubNames { get; init; } = [];

    /// <summary>Whether an approved pull request is waited on to be merged.</summary>
    public bool IsAwaitingMerge { get; init; }

    public static DuePauseView From(DuePauseFacts facts)
    {
        WorkingCalendar calendar = facts.Calendar;
        DateOnly paused = calendar.DayOf(facts.PausedAt);
        List<DeliverableView> waiting = (facts.Review?.Deliverables ?? []).Where(deliverable => deliverable is { IsOptional: false, IsPending: true }).ToList();
        List<DecisionRoundView> asked = facts.Decisions.Where(decision => decision.IsWaiting).Select(decision => decision.Rounds[^1]).ToList();
        List<PullRequestView> pulls = waiting.Select(deliverable => deliverable.PullRequest).OfType<PullRequestView>().Where(pull => pull.IsDeciding).ToList();
        return new DuePauseView(facts.LateDays, waiting.Count > 0, calendar.WorkingDaysBetween(paused, calendar.Today),
            waiting.SelectMany(deliverable => deliverable.WaitingOn).Concat(asked.Select(round => round.Decider).OfType<PersonSummary>()).DistinctBy(person => person.Id).ToList(),
            waiting.Select(deliverable => deliverable.Team).Concat(asked.Select(round => round.Team)).OfType<TeamSummary>().DistinctBy(team => team.Id).ToList())
        {
            GitHubNames = pulls.Where(pull => !pull.IsAwaitingMerge).SelectMany(pull => pull.RequestedNames).Distinct().ToList(),
            IsAwaitingMerge = pulls.Any(pull => pull.IsAwaitingMerge),
        };
    }
}
