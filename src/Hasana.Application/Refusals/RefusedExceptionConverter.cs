using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Hasana.Application.Forms;
using Hasana.RemoteService;

namespace Hasana.Application.Refusals;

/// <summary>Carries a <see cref="RefusedException" /> across the HTTP API as its <see cref="Refusal" /> code, and an <see cref="AnswersRefusedException" /> as its refused answers.</summary>
internal sealed class RefusedExceptionConverter : IRemoteExceptionConverter
{
    private const string TYPE = "refused";
    private const string ANSWERS_TYPE = "answers-refused";

    public bool TryToError(Exception exception, [NotNullWhen(true)] out RemoteError? error)
    {
        error = exception switch
        {
            AnswersRefusedException answers => new RemoteError(ANSWERS_TYPE, RemoteJson.ToElement(answers.Answers)),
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
            _ => null,
        };
        return exception is not null;
    }
}
