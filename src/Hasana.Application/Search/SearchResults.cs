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

    /// <summary>What a search of every kind found.</summary>
    public static SearchResults From(SearchResultsReadout readout) =>
        new(readout.Tasks, readout.Projects, readout.Teams, readout.People, readout.RecordedDecisions, readout.Goals, readout.Forms);

    /// <summary>What a search of tasks alone found.</summary>
    public static SearchResults Of(SearchGroup<TaskResult> tasks) => Empty with { Tasks = tasks };

    /// <summary>What a search of projects alone found.</summary>
    public static SearchResults Of(SearchGroup<ProjectSummary> projects) => Empty with { Projects = projects };

    /// <summary>The tasks behind a Report's number, and what they leave out of it.</summary>
    public static SearchResults OfReport(SearchGroup<TaskResult> tasks, ReportRemainder? remainder) => Empty with { Tasks = tasks, Remainder = remainder };

    /// <summary>These results with their tasks after those of <paramref name="earlier" />, each task once.</summary>
    public SearchResults After(SearchResults earlier) =>
        this with { Tasks = Tasks with { Items = earlier.Tasks.Items.Concat(Tasks.Items).DistinctBy(task => task.Id).ToList() } };
}

/// <summary>What a search of every kind found, by kind.</summary>
public readonly record struct SearchResultsReadout(
    SearchGroup<TaskResult> Tasks,
    SearchGroup<ProjectSummary> Projects,
    SearchGroup<TeamSummary> Teams,
    SearchGroup<PersonSummary> People,
    SearchGroup<RecordedDecisionResult> RecordedDecisions,
    SearchGroup<GoalSummary> Goals,
    SearchGroup<FormResult> Forms);
