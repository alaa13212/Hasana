using Hasana.Application.Refusals;
using Hasana.Application.Sections;

namespace Hasana.Infrastructure.Projects;

/// <summary>Removes sections of projects and puts them back, within an open change of the project.</summary>
internal interface IRemovedSections
{
    /// <summary>Removes a section, moving its tasks to no section, and keeps what puts it back for a while; refuses with <see cref="Refusal.UnknownSection" />.</summary>
    Task RemoveAsync(RemoveSectionForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Puts a removed section back in its place with its folds, with the tasks nobody moved to another section or out of the project since, in their order, and
    ///     with the Forms that put tasks in it; nothing for one that is there. Refuses with <see cref="Refusal.UndoExpired" />.
    /// </summary>
    Task RestoreAsync(RemoveSectionForm form, CancellationToken cancellationToken);
}
