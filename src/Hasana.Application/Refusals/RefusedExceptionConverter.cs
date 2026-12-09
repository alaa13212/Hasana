using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Hasana.RemoteService;

namespace Hasana.Application.Refusals;

/// <summary>Carries a <see cref="RefusedException" /> across the HTTP API as its <see cref="Refusal" /> code.</summary>
internal sealed class RefusedExceptionConverter : IRemoteExceptionConverter
{
    private const string TYPE = "refused";

    public bool TryToError(Exception exception, [NotNullWhen(true)] out RemoteError? error)
    {
        error = exception is RefusedException refused ? new RemoteError(TYPE, RemoteJson.ToElement(refused.Reason)) : null;
        return error is not null;
    }

    public bool TryToException(RemoteError error, [NotNullWhen(true)] out Exception? exception)
    {
        exception = error.Type == TYPE ? new RefusedException(error.Data.Deserialize<Refusal>(RemoteJson.OPTIONS)) : null;
        return exception is not null;
    }
}
