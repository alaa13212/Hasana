namespace Hasana.Application.Push;

/// <summary>The browser the current request comes from; on the server only, never called over HTTP.</summary>
public interface ICurrentBrowser
{
    /// <summary>The key that tells the browser from every other; null until <see cref="KeepKey" /> gave it one, and outside a request.</summary>
    Guid? Key { get; }

    /// <summary>What the browser calls itself; empty when it does not say.</summary>
    string UserAgent { get; }

    /// <summary>The browser's key, new when it had none, which it keeps for as long as browsers allow from now.</summary>
    Guid KeepKey();
}
