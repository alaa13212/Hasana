using Hasana.Application.Forms;
using Hasana.Application.Goals;
using Hasana.Application.Projects;
using Hasana.Application.Search;
using Hasana.Application.Teams;
using Hasana.Domain.Extensions;

namespace Hasana.Server.Client.Components;

/// <summary>Something the words typed in the search box find, which opens at <paramref name="Href" />, with what tells it apart, such as its project.</summary>
public sealed record FoundItem(SearchKind Kind, long Id, string Name, string? Detail, string Href, bool IsClosed = false)
{
    /// <summary>How many of one kind other than tasks are listed at most.</summary>
    private const int MOST_OF_A_KIND = 3;

    /// <summary>Where a task has a word its name lacks; null for another kind and for a name that has them all.</summary>
    public SearchExcerpt? Excerpt { get; init; }

    /// <summary>The first few items of <paramref name="found" /> that have a page to open, projects first.</summary>
    public static IReadOnlyList<FoundItem> ListOf(SearchResults found, string words) =>
    [
        .. found.Projects.Items.Take(MOST_OF_A_KIND).Select(project => new FoundItem(SearchKind.Project, project.Id, project.Name, project.TeamName, ProjectLink.PathOf(project.Id))),
        .. found.Tasks.Items.Select(task => new FoundItem(SearchKind.Task, task.Id, task.Name, task.ProjectName, AddressOf(task, words), task.Status.IsClosed()) { Excerpt = task.Excerpt }),
        .. found.Goals.Items.Take(MOST_OF_A_KIND).Select(goal => new FoundItem(SearchKind.Goal, goal.Id, goal.Name, goal.TeamName, GoalLink.PathOf(goal.Id))),
        .. found.Teams.Items.Take(MOST_OF_A_KIND).Select(team => new FoundItem(SearchKind.Team, team.Id, team.Name, null, TeamLink.PathOf(team.Id))),
        .. found.Forms.Items.Take(MOST_OF_A_KIND).Select(form => new FoundItem(SearchKind.Form, form.Id, form.Name, form.TeamName, FormLink.PathOf(form.LinkKey))),
    ];

    /// <summary>The page of the task's project with its pane open, or the results for <paramref name="words" /> with it when no project page shows it.</summary>
    private static string AddressOf(TaskResult task, string words) =>
        task.ProjectId is { } projectId ? ProjectLink.TaskPathOf(projectId, task.Id) : $"{SearchAddress.Write(SearchQuery.EMPTY.WithWords(words))}&{ProjectLink.TASK_QUERY}={task.Id}";
}
