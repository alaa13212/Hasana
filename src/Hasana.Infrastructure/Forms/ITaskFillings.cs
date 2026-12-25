using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Forms;

/// <summary>Reads Offered forms as the Actor fills them in on tasks, and checks what they send.</summary>
internal interface ITaskFillings
{
    /// <summary>The Offered form whose link has <paramref name="key" />, read as an open one; refuses one that takes no answers or that its team does not offer.</summary>
    Task<Form> FindOfferedAsync(Guid key, CancellationToken cancellationToken);

    /// <summary><paramref name="task" /> as the Actor fills in <paramref name="form" /> on it.</summary>
    Task<FilledTask> ReadFilledAsync(TaskItem task, Form form, CancellationToken cancellationToken);

    /// <summary>
    ///     What <paramref name="submission" /> fills in on <paramref name="task" />. Refuses answers too long together, a Form that may not be filled in on it or that changed since, answers that are
    ///     missing or wrong, and, last, with <see cref="Refusal.MoreReadersNotConfirmed" /> readers the sender has not confirmed.
    /// </summary>
    Task<TaskFilling> AcceptAsync(TaskItem task, TaskFormSubmission submission, CancellationToken cancellationToken);
}
