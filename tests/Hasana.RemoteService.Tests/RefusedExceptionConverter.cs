using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Hasana.RemoteService.Tests;

internal sealed class RefusedExceptionConverter : IRemoteExceptionConverter
{
    private const string TYPE = "refused";

    public bool TryToError(Exception exception, [NotNullWhen(true)] out RemoteError? error)
    {
        error = exception is RefusedException refused ? new RemoteError(TYPE, RemoteJson.ToElement(refused.Message)) : null;
        return error is not null;
    }

    public bool TryToException(RemoteError error, [NotNullWhen(true)] out Exception? exception)
    {
        exception = error.Type == TYPE ? new RefusedException(error.Data.Deserialize<string>(RemoteJson.OPTIONS)!) : null;
        return exception is not null;
    }
}
