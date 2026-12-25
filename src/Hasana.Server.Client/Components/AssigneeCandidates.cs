using Hasana.Application.People;
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>Whom a task can go to: the people of its team, led by its assignee when they are not among them, and every team with its people.</summary>
public sealed record AssigneeCandidates(IReadOnlyList<PersonSummary> People, IReadOnlyList<TeamChoice> Destinations)
{
    /// <summary>Nobody to offer.</summary>
    public static readonly AssigneeCandidates NONE = new([], []);

    /// <summary>Reads whom <paramref name="task" /> can go to; nobody of its team when the caller may not assign it.</summary>
    public static async Task<AssigneeCandidates> ReadAsync(ITaskService tasks, TaskDetail task)
    {
        if (!task.CanAssign && !task.CanReturn)
            return NONE;

        IReadOnlyList<PersonSummary> people = task.CanAssign ? await tasks.GetAssignableAsync(task.Id, CancellationToken.None) : [];
        bool isAssigneeAdded = task.CanAssign && task.Assignee is not null && !people.Contains(task.Assignee);
        return new AssigneeCandidates(isAssigneeAdded ? [task.Assignee!, .. people] : people, await tasks.GetDestinationsAsync(task.Id, CancellationToken.None));
    }

    /// <summary>Nobody when no one has <paramref name="task" />, then the people of its team, the one with <paramref name="readerId" /> first, then those of other teams.</summary>
    public IReadOnlyList<AssigneeChoice?> ChoicesFor(TaskDetail task, long? readerId) =>
    [
        .. task.Assignee is null ? new AssigneeChoice?[] { null } : [],
        .. People.OrderBy(person => person.Id != readerId).Select(person => new AssigneeChoice(person.Id)),
        .. Destinations.Where(team => team.Id != task.AssigneeTeam?.Id).SelectMany(team => team.People
            .Where(person => !IsInTeam(person.Id) && person.Id != task.Assignee?.Id)
            .Select(person => new AssigneeChoice(person.Id, team.Id))),
    ];

    /// <summary>Whether the person is offered as one of the task's own team.</summary>
    public bool IsInTeam(long personId) => People.Any(person => person.Id == personId);

    /// <summary>The name of the person <paramref name="choice" /> names; empty for one not offered.</summary>
    public string NameOf(AssigneeChoice choice) =>
        People.FirstOrDefault(person => person.Id == choice.PersonId)?.Name
        ?? Destinations.SelectMany(team => team.People).FirstOrDefault(person => person.Id == choice.PersonId)?.Name
        ?? string.Empty;

    /// <summary>Whether the team with <paramref name="teamId" /> takes the task only through one of its Offered forms.</summary>
    public bool IsFormRequiredBy(long? teamId) => Destinations.Any(team => team.Id == teamId && team.IsFormRequired);

    /// <summary>The name of the team with <paramref name="teamId" />; null for none and for one not offered.</summary>
    public string? TeamNameOf(long? teamId) => Destinations.FirstOrDefault(team => team.Id == teamId)?.Name;
}
