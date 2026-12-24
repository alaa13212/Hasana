using Hasana.Application.Push;

namespace Hasana.Server.Client.Browser;

/// <summary>The browser's own side of push: its permission, its registration with a push service and the messages opened there.</summary>
public interface IBrowserPush
{
    Task<PushAbility> ReadAbilityAsync();

    /// <summary>Has the browser ask the person and registers it under Hasana's <paramref name="publicKey" />; null when the person or the browser's push service refuses.</summary>
    Task<PushDeviceForm?> AskAsync(string publicKey);

    /// <summary>Registers the browser, which already may show messages, under <paramref name="publicKey" /> unless it is; null when its push service refuses.</summary>
    Task<PushDeviceForm?> RegisterAsync(string publicKey);

    /// <summary>The registration the browser holds; null for none.</summary>
    Task<PushDeviceForm?> FindAsync();

    /// <summary>Drops the registration the browser holds, if any, waiting no longer than two seconds.</summary>
    Task EndAsync();

    /// <summary>Runs <paramref name="open" /> with the address of each message the person opens while the page shows, until the returned handle is disposed.</summary>
    Task<IAsyncDisposable> WatchOpenedAsync(Func<string, Task> open);
}
