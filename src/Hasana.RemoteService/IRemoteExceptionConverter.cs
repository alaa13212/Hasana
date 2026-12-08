using System.Diagnostics.CodeAnalysis;

namespace Hasana.RemoteService;

/// <summary>
///     Carries one family of domain exceptions across the wire. The transport knows no domain exception; anything no
///     converter claims becomes a logged fault that never reaches the caller.
/// </summary>
public interface IRemoteExceptionConverter
{
    /// <summary>Server side: the wire form of <paramref name="exception" />, if this converter owns it.</summary>
    bool TryToError(Exception exception, [NotNullWhen(true)] out RemoteError? error);

    /// <summary>Client side: the exception <paramref name="error" /> stands for, if this converter owns its type.</summary>
    bool TryToException(RemoteError error, [NotNullWhen(true)] out Exception? exception);
}
