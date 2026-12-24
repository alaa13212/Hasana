using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Domain.Forms;

namespace Hasana.Infrastructure.Forms;

/// <summary>Makes tasks of the answers sent through Forms.</summary>
internal interface IFormTasks
{
    /// <summary>
    ///     Makes the task <paramref name="filling" /> asks for through <paramref name="form" />, whose project the open change holds, in the Intake of the team
    ///     that owns the project; refuses with <see cref="Refusal.AnswersTooLong" /> answers longer than a description. Answers its id.
    /// </summary>
    Task<long> MakeAsync(Form form, FormFilling filling, CancellationToken cancellationToken);

    /// <summary>Follows, tells and relates whoever and whatever the description of the task with <paramref name="taskId" /> mentions.</summary>
    Task SettleMentionsAsync(long taskId, CancellationToken cancellationToken);
}
