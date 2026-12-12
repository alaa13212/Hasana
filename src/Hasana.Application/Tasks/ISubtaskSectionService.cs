using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.RemoteService;

namespace Hasana.Application.Tasks;

/// <summary>
///     The sections among a task's subtasks, changed by whoever may change the task. Everyone else is refused with
///     <see cref="Refusal.ProjectChangeNotAllowed" />, or <see cref="Refusal.UnknownTask" /> when they may not read it, and a section
///     that is not the task's with <see cref="Refusal.UnknownSection" />.
/// </summary>
[RemoteService]
public interface ISubtaskSectionService
{
    /// <summary>Adds a section after the task's last one and answers its id.</summary>
    Task<long> AddSectionAsync(NewSubtaskSectionForm form, CancellationToken cancellationToken);

    Task RenameSectionAsync(RenameSectionForm form, CancellationToken cancellationToken);

    /// <summary>Moves a section among the task's sections.</summary>
    Task MoveSectionAsync(MoveSectionForm form, CancellationToken cancellationToken);

    /// <summary>Removes a section, moving its subtasks to no section, after those already there and in the same order.</summary>
    Task RemoveSectionAsync(RemoveSectionForm form, CancellationToken cancellationToken);
}
