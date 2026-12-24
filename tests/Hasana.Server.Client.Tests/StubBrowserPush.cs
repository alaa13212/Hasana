using Hasana.Application.Push;
using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserPush" /> whose permission and registration the test picks.</summary>
internal sealed class StubBrowserPush : IBrowserPush
{
    public static readonly PushDeviceForm REGISTRATION = new() { Address = "https://fcm.googleapis.com/fcm/send/a", PublicKey = "key", Secret = "secret" };

    private Func<string, Task>? _open;

    public PushAbility Ability { get; set; } = PushAbility.Unsupported;

    /// <summary>What <see cref="Ability" /> becomes once the person is asked.</summary>
    public PushAbility Answer { get; set; } = PushAbility.Allowed;

    /// <summary>What the browser's push service answers a registration with.</summary>
    public PushDeviceForm? Offered { get; set; } = REGISTRATION;

    /// <summary>The registration the browser holds.</summary>
    public PushDeviceForm? Held { get; set; }

    /// <summary>The key the browser last registered under.</summary>
    public string? RegisteredKey { get; private set; }

    public bool IsWatched => _open is not null;

    public Task<PushAbility> ReadAbilityAsync() => Task.FromResult(Ability);

    public Task<PushDeviceForm?> AskAsync(string publicKey)
    {
        Ability = Answer;
        return Ability == PushAbility.Allowed ? RegisterAsync(publicKey) : Task.FromResult<PushDeviceForm?>(null);
    }

    public Task<PushDeviceForm?> RegisterAsync(string publicKey)
    {
        RegisteredKey = publicKey;
        Held = Offered;
        return Task.FromResult(Held);
    }

    public Task<PushDeviceForm?> FindAsync() => Task.FromResult(Held);

    public Task EndAsync()
    {
        Held = null;
        return Task.CompletedTask;
    }

    public Task<IAsyncDisposable> WatchOpenedAsync(Func<string, Task> open)
    {
        _open = open;
        return Task.FromResult<IAsyncDisposable>(new StopWatching(() => _open = null));
    }

    /// <summary>Opens a message about <paramref name="address" />, as a click on it would.</summary>
    public Task OpenAsync(string address) => _open!(address);
}
