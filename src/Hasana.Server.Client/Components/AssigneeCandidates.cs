using Hasana.Application.People;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Components;

/// <summary>Whom a task can go to: the people of its team, led by its assignee when they are not among them, and every team with its people.</summary>
public sealed class AssigneeCandidates(IReadOnlyList<PersonSummary> people, IReadOnlyList<TeamChoice> destinations)
{
    /// <summary>Nobody to offer.</summary>
    public static readonly AssigneeCandidates NONE = new([], []);

    private readonly Lazy<HashSet<long>> _inTeam = new(() => people.Select(person => person.Id).ToHashSet());

    private readonly Lazy<Dictionary<long, string>> _names =
        new(() => people.Concat(destinations.SelectMany(team => team.People)).DistinctBy(person => person.Id).ToDictionary(person => person.Id, person => person.Name));

    private readonly Lazy<Dictionary<long, string>> _teamNames = new(() => destinations.DistinctBy(team => team.Id).ToDictionary(team => team.Id, team => team.Name));

    /// <summary>The people of the task's team.</summary>
    public IReadOnlyList<PersonSummary> People { get; } = people;

    /// <summary>Every team with its people.</summary>
    public IReadOnlyList<TeamChoice> Destinations { get; } = destinations;

    /// <summary><paramref name="reader" /> alone, in the team where <paramref name="rights" /> let them take the task on; nobody when they may not.</summary>
    public static AssigneeCandidates OfReader(TaskRowRights? rights, SignedInPerson? reader)
    {
        if (reader is null || rights?.Allows(TaskActs.TakeOn) != true)
            return NONE;

        PersonSummary self = PersonSummary.Named(reader.Id, reader.Name);
        return rights.TakenOnInTeamId is { } teamId ? new AssigneeCandidates([], [TeamChoice.OfOnly(teamId, self)]) : new AssigneeCandidates([self], []);
    }

    /// <summary>Reads whom <paramref name="task" /> can go to; nobody of its team when the caller may not assign it, and nobody without a connection.</summary>
    public static async Task<AssigneeCandidates> ReadAsync(ITaskService tasks, TaskDetail task)
    {
        if (!task.CanAssign && !task.CanReturn)
            return NONE;

        Task<IReadOnlyList<TeamChoice>> destinationsRead = tasks.GetDestinationsAsync(task.Id, CancellationToken.None).OrIfOfflineAsync([]);
        IReadOnlyList<PersonSummary> people = task.CanAssign ? await tasks.GetAssignableAsync(task.Id, CancellationToken.None).OrIfOfflineAsync([]) : [];
        return new AssigneeCandidates(people, await destinationsRead).For(task);
    }

    /// <summary>Reads the task <paramref name="taskId" /> and whom it can go to at once, as <see cref="ReadAsync(ITaskService, TaskDetail)" /> answers it.</summary>
    public static async Task<(TaskDetail Task, AssigneeCandidates Candidates)> ReadWithTaskAsync(ITaskService tasks, long taskId)
    {
        Task<TaskDetail> taskRead = tasks.GetTaskAsync(taskId, CancellationToken.None);
        Task<IReadOnlyList<TeamChoice>> destinationsRead = tasks.GetDestinationsAsync(taskId, CancellationToken.None).OrIfOfflineAsync([]);
        Task<IReadOnlyList<PersonSummary>> peopleRead = tasks.GetAssignableAsync(taskId, CancellationToken.None).OrIfOfflineAsync([]);
        TaskDetail task = await taskRead;
        return (task, new AssigneeCandidates(await peopleRead, await destinationsRead).For(task));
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
    public bool IsInTeam(long personId) => _inTeam.Value.Contains(personId);

    /// <summary>The name of the person <paramref name="choice" /> names; empty for one not offered.</summary>
    public string NameOf(AssigneeChoice choice) => _names.Value.GetValueOrDefault(choice.PersonId, string.Empty);

    /// <summary>The name of the team with <paramref name="teamId" />; null for none and for one not offered.</summary>
    public string? TeamNameOf(long? teamId) => teamId is { } id ? _teamNames.Value.GetValueOrDefault(id) : null;

    /// <summary>Those of <paramref name="task" /> as far as the caller may assign it or pass it on, led by its assignee when they are not of its team.</summary>
    private AssigneeCandidates For(TaskDetail task)
    {
        if (!task.CanAssign)
            return task.CanReturn ? new AssigneeCandidates([], Destinations) : NONE;

        return task.Assignee is { } assignee && !People.Contains(assignee) ? new AssigneeCandidates([assignee, .. People], Destinations) : this;
    }
}
