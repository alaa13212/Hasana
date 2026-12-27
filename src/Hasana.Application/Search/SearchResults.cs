using Hasana.Application.Goals;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Reports;
using Hasana.Application.Teams;

namespace Hasana.Application.Search;

/// <summary>What a search found, by kind.</summary>
/// <param name="Remainder">What the list behind a Report's number leaves out; null for a search from no Report.</param>
/// <param name="Near">What the tasks are when nothing is what the search asked for; null when they are what it asked for.</param>
public sealed record SearchResults(
    SearchGroup<TaskResult> Tasks,
    SearchGroup<ProjectSummary> Projects,
    SearchGroup<TeamSummary> Teams,
    SearchGroup<PersonSummary> People,
    SearchGroup<RecordedDecisionResult> RecordedDecisions,
    SearchGroup<GoalSummary> Goals,
    SearchGroup<FormResult> Forms,
    ReportRemainder? Remainder,
    NearMatch? Near)
{
    /// <summary>Results with nothing found.</summary>
    public static SearchResults Empty { get; } = new(SearchGroup<TaskResult>.Empty, SearchGroup<ProjectSummary>.Empty, SearchGroup<TeamSummary>.Empty, SearchGroup<PersonSummary>.Empty,
        SearchGroup<RecordedDecisionResult>.Empty, SearchGroup<GoalSummary>.Empty, SearchGroup<FormResult>.Empty, null, null);

    /// <summary>Whether nothing of any kind was found.</summary>
    public bool IsEmpty => Tasks.Total + Projects.Total + Teams.Total + People.Total + RecordedDecisions.Total + Goals.Total + Forms.Total == 0;

    /// <summary>What a search of tasks alone found.</summary>
    public static SearchResults Of(SearchGroup<TaskResult> tasks) => Empty with { Tasks = tasks };

    /// <summary>The tasks nearest to a search that found nothing; nothing when <paramref name="tasks" /> is empty.</summary>
    public static SearchResults NearestOf(NearMatch near, SearchGroup<TaskResult> tasks) => tasks.Items.Count == 0 ? Empty : Empty with { Tasks = tasks, Near = near };

    /// <summary>What a search of projects alone found.</summary>
    public static SearchResults Of(SearchGroup<ProjectSummary> projects) => Empty with { Projects = projects };

    /// <summary>The tasks behind a Report's number, and what they leave out of it.</summary>
    public static SearchResults OfReport(SearchGroup<TaskResult> tasks, ReportRemainder? remainder) => Empty with { Tasks = tasks, Remainder = remainder };

    /// <summary>These results with what <paramref name="change" /> makes of the tasks found.</summary>
    public SearchResults Changing(Func<IReadOnlyList<TaskResult>, IReadOnlyList<TaskResult>> change)
    {
        IReadOnlyList<TaskResult> changed = change(Tasks.Items);
        return this with { Tasks = new SearchGroup<TaskResult>(changed, Tasks.Total + changed.Count - Tasks.Items.Count) };
    }

    /// <summary>These results with their tasks after those of <paramref name="earlier" />, each task once.</summary>
    public SearchResults After(SearchResults earlier) =>
        this with { Tasks = Tasks with { Items = earlier.Tasks.Items.Concat(Tasks.Items).DistinctBy(task => task.Id).ToList() } };
}
