using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Hasana.RemoteService.Tests;

internal sealed class RefusedExceptionConverter : IRemoteExceptionConverter
{
    public const string TOO_LARGE = "Too large";

    private const string TYPE = "refused";

    public bool TryToError(Exception exception, [NotNullWhen(true)] out RemoteError? error)
    {
        error = exception switch
        {
            RefusedException refused => new RemoteError(TYPE, RemoteJson.ToElement(refused.Message)),
            RemoteCallTooLargeException => new RemoteError(TYPE, RemoteJson.ToElement(TOO_LARGE)),
            _ => null,
        };
        return error is not null;
    }

    public bool TryToException(RemoteError error, [NotNullWhen(true)] out Exception? exception)
    {
        exception = error.Type == TYPE ? new RefusedException(error.Data.Deserialize<string>(RemoteJson.OPTIONS)!) : null;
        return exception is not null;
    }
}
