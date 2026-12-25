using Hasana.Application.Goals;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Reports;
using Hasana.Application.Teams;

namespace Hasana.Application.Search;

/// <summary>What a search found, by kind.</summary>
public sealed record SearchResults(
    SearchGroup<TaskResult> Tasks,
    SearchGroup<ProjectSummary> Projects,
    SearchGroup<TeamSummary> Teams,
    SearchGroup<PersonSummary> People,
    SearchGroup<RecordedDecisionResult> RecordedDecisions,
    SearchGroup<GoalSummary> Goals,
    SearchGroup<FormResult> Forms)
{
    /// <summary>Results with nothing found.</summary>
    public static SearchResults Empty { get; } = new(SearchGroup<TaskResult>.Empty, SearchGroup<ProjectSummary>.Empty, SearchGroup<TeamSummary>.Empty, SearchGroup<PersonSummary>.Empty,
        SearchGroup<RecordedDecisionResult>.Empty, SearchGroup<GoalSummary>.Empty, SearchGroup<FormResult>.Empty);

    /// <summary>What the list behind a Report's number leaves out; null for a search from no Report.</summary>
    public ReportRemainder? Remainder { get; init; }

    /// <summary>Whether nothing of any kind was found.</summary>
    public bool IsEmpty => Tasks.Total + Projects.Total + Teams.Total + People.Total + RecordedDecisions.Total + Goals.Total + Forms.Total == 0;
}
