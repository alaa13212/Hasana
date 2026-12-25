using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>Reads who is signed in as it shows, and asks again and again while there is no connection.</summary>
public abstract class SignInStateBase : ComponentBase, IDisposable
{
    /// <summary>How long after Hasana did not answer it is asked again.</summary>
    public static readonly TimeSpan ASK_EVERY = TimeSpan.FromSeconds(10);

    private ITimer? _asking;
    private bool _isDisposed;

    /// <summary>The browser's sign-in state; null until it is read.</summary>
    protected SignInState? State { get; private set; }

    /// <summary>Whether Hasana could not be reached and this device stores no state either.</summary>
    protected bool IsUnreachable { get; private set; }

    [Inject]
    private ISignInService SignInService { get; set; } = null!;

    [Inject]
    private TimeProvider Clock { get; set; } = null!;

    public void Dispose()
    {
        _isDisposed = true;
        _asking?.Dispose();
        GC.SuppressFinalize(this);
    }

    protected override Task OnInitializedAsync() => ReadStateAsync();

    /// <summary>Runs once <see cref="State" /> is read.</summary>
    protected virtual void OnStateRead()
    {
    }

    private async Task ReadStateAsync()
    {
        try
        {
            State = await SignInService.GetStateAsync(CancellationToken.None);
        }
        catch (RefusedException refused) when (refused.Reason == Refusal.NoConnection)
        {
            IsUnreachable = true;
            _asking?.Dispose();
            _asking = _isDisposed ? null : Clock.CreateTimer(_ => _ = InvokeAsync(ReadAgainAsync), null, ASK_EVERY, Timeout.InfiniteTimeSpan);
            return;
        }

        IsUnreachable = false;
        OnStateRead();
    }

    private async Task ReadAgainAsync()
    {
        if (_isDisposed)
            return;

        await ReadStateAsync();
        StateHasChanged();
    }
}
