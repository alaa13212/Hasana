using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Hasana.Application.Forms;
using Hasana.Application.Selections;
using Hasana.Application.TaskTemplates;
using Hasana.RemoteService;

namespace Hasana.Application.Refusals;

/// <summary>
///     Carries a <see cref="RefusedException" /> across the HTTP API as its <see cref="Refusal" /> code, an <see cref="AnswersRefusedException" /> as its refused answers, a
///     <see cref="TemplateAssigneesRefusedException" /> as its refused assignees and a <see cref="SelectionRefusedException" /> as the tasks in the way. A <see cref="RemoteCallTooLargeException" /> goes as <see cref="Refusal.TooMuchSent" />.
/// </summary>
internal sealed class RefusedExceptionConverter : IRemoteExceptionConverter
{
    private const string TYPE = "refused";
    private const string ANSWERS_TYPE = "answers-refused";
    private const string TEMPLATE_ASSIGNEES_TYPE = "template-assignees-refused";
    private const string SELECTION_TYPE = "selection-refused";

    public bool TryToError(Exception exception, [NotNullWhen(true)] out RemoteError? error)
    {
        error = exception switch
        {
            AnswersRefusedException answers => new RemoteError(ANSWERS_TYPE, RemoteJson.ToElement(answers.Answers)),
            TemplateAssigneesRefusedException assignees => new RemoteError(TEMPLATE_ASSIGNEES_TYPE, RemoteJson.ToElement(assignees.Refusal)),
            SelectionRefusedException selection => new RemoteError(SELECTION_TYPE, RemoteJson.ToElement(selection.Tasks)),
            RemoteCallTooLargeException => new RemoteError(TYPE, RemoteJson.ToElement(Refusal.TooMuchSent)),
            RefusedException refused => new RemoteError(TYPE, RemoteJson.ToElement(refused.Reason)),
            _ => null,
        };
        return error is not null;
    }

    public bool TryToException(RemoteError error, [NotNullWhen(true)] out Exception? exception)
    {
        exception = error.Type switch
        {
            TYPE => new RefusedException(error.Data.Deserialize<Refusal>(RemoteJson.OPTIONS)),
            ANSWERS_TYPE => new AnswersRefusedException(error.Data.Deserialize<IReadOnlyList<AnswerRefusal>>(RemoteJson.OPTIONS)!),
            TEMPLATE_ASSIGNEES_TYPE => new TemplateAssigneesRefusedException(error.Data.Deserialize<TemplateAssigneesRefusal>(RemoteJson.OPTIONS)!),
            SELECTION_TYPE => new SelectionRefusedException(error.Data.Deserialize<IReadOnlyList<BlockingTask>>(RemoteJson.OPTIONS)!),
            _ => null,
        };
        return exception is not null;
    }
}
