using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Projects;

/// <summary>Changes the Project roles, which <see cref="ProjectOverview.Roles" /> lists; whoever works on the owning team's projects may.</summary>
[RemoteService]
public interface IProjectRoleService
{
    /// <summary>
    ///     Gives a person the role with the form's label, replacing the one they hold; they are not told. Refuses with
    ///     <see cref="Refusal.ProjectChangeNotAllowed" />, with <see cref="Refusal.UnknownPerson" /> for a person who is not active, and with
    ///     <see cref="Refusal.ProjectRolePersonCannotRead" /> for one who may not read the project.
    /// </summary>
    Task SetRoleAsync(ProjectRoleForm form, CancellationToken cancellationToken);

    /// <summary>Takes a person's role away; one who holds none changes nothing.</summary>
    Task RemoveRoleAsync(long projectId, long personId, CancellationToken cancellationToken);

    /// <summary>The people who may be given a role, those who may read the project, ordered by name.</summary>
    Task<IReadOnlyList<PersonSummary>> GetRoleCandidatesAsync(long projectId, CancellationToken cancellationToken);
}
