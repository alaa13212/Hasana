using Hasana.Domain.Forms;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Rules;

/// <summary>Keeps, with the save to come, what things that Rules name were called before they are removed for good.</summary>
internal interface IRuleGoneNames
{
    /// <summary>Keeps the names of those of <paramref name="sections" /> that a Rule names.</summary>
    Task KeepSectionsAsync(IReadOnlyCollection<Section> sections, CancellationToken cancellationToken);

    /// <summary>As <see cref="KeepSectionsAsync" />, for sections people made on their own My Tasks.</summary>
    Task KeepMySectionsAsync(IReadOnlyCollection<MyTaskSection> sections, CancellationToken cancellationToken);

    /// <summary>Keeps the names of the deliverable kinds of the team with <paramref name="teamId" /> that a Rule names; a built-in kind without a name of its own has none to keep.</summary>
    Task KeepKindsAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>Keeps the names of those of the tasks with <paramref name="taskIds" /> that a Rule names.</summary>
    Task KeepTasksAsync(long[] taskIds, CancellationToken cancellationToken);

    /// <summary>Keeps the names of the Forms of <paramref name="forms" /> that a Rule names.</summary>
    Task KeepFormsAsync(IQueryable<Form> forms, CancellationToken cancellationToken);

    /// <summary>Keeps at once, with the Rules of Intakes that ask by name for one of the Custom fields with <paramref name="fieldIds" />, called as they are stored, that the field was called so, and holds the fields until the open transaction ends.</summary>
    Task TraceFieldsAsync(long[] fieldIds, CancellationToken cancellationToken);

    /// <summary>
    ///     Keeps the names of the project with <paramref name="projectId" /> and of its Forms and Custom fields, those that a Rule names, and who could read it, if any name of the project or of what was in it is kept. Its own Rules
    ///     and tasks have to be removed first; names that only those Rules needed go.
    /// </summary>
    Task KeepProjectAsync(long projectId, CancellationToken cancellationToken);
}
