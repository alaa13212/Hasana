using Hasana.Application.Refusals;
using Hasana.Domain.Forms;

namespace Hasana.Infrastructure.Forms;

/// <summary>Makes tasks of the answers sent through Forms, and puts answers on tasks there are.</summary>
internal interface IFormTasks
{
    /// <summary>
    ///     Makes the task <paramref name="content" /> asks for through <paramref name="form" />, whose project the open change holds, sent where the Form
    ///     says; refuses with <see cref="Refusal.AnswersTooLong" /> answers longer than a description. Answers its id.
    /// </summary>
    Task<long> MakeAsync(Form form, FormContent content, CancellationToken cancellationToken);

    /// <summary>
    ///     Puts the answers of <paramref name="filled" /> on its task, which the open change holds with the project of the Form, and lists it there, all recorded in its history. The
    ///     name stays. Refuses with <see cref="Refusal.AnswersTooLong" /> answers longer than a description, and with <see cref="Refusal.NoRoomForAnswers" /> those too long below what it says already.
    /// </summary>
    Task FillInAsync(TaskFilling filled, CancellationToken cancellationToken);
}
