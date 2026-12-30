using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;

namespace Hasana.Infrastructure.Projects;

/// <summary>Which of some people may read which of some projects, at one moment.</summary>
internal sealed class ProjectReadings(ReadingFacts facts)
{
    private readonly Dictionary<long, Project> _projects = facts.Projects.ToDictionary(project => project.Id);
    private readonly Dictionary<long, Person> _people = facts.People.ToDictionary(person => person.Id);
    private readonly ILookup<long, TeamMembership> _held = facts.Memberships.ToLookup(membership => membership.PersonId);
    private readonly HashSet<(long ProjectId, long PersonId)> _members = facts.Members.Select(member => (member.ProjectId, member.PersonId)).ToHashSet();

    /// <summary>The same with <paramref name="project" /> in place of the one with its id.</summary>
    public ProjectReadings With(Project project) => new(facts with { Projects = [.. facts.Projects.Where(other => other.Id != project.Id), project] });

    /// <summary>Whether the person is active and may read the project.</summary>
    public bool IsReader(long projectId, long personId) => _people.TryGetValue(personId, out Person? person) && !person.IsDeactivated && MayRead(projectId, personId);

    /// <summary>Whether the person may read the project, or might if they were not deactivated.</summary>
    public bool MayRead(long projectId, long personId) =>
        _projects.TryGetValue(projectId, out Project? project) && _people.TryGetValue(personId, out Person? person)
        && project.IsReadableBy(facts.Tree.RightsIn(project.TeamId, WorkspaceStanding.Of(person, _held[personId])), new ReaderStanding(person.IsWorkspaceAdmin, _members.Contains((projectId, personId))));
}
