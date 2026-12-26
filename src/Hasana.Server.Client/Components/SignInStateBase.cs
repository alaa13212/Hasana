using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Server.Client.Offline;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>Reads who is signed in as it shows, and asks again and again while there is no connection.</summary>
public abstract class SignInStateBase : ComponentBase, IDisposable
{
    /// <summary>How long after Hasana did not answer it is asked again.</summary>
    public static readonly TimeSpan ASK_EVERY = TimeSpan.FromSeconds(10);

    private readonly LateReading _reading = new();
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

    [Inject]
    private IDeviceCopies Copies { get; set; } = null!;

    [Inject]
    private NavigationManager Address { get; set; } = null!;

    public void Dispose()
    {
        _isDisposed = true;
        _asking?.Dispose();
        GC.SuppressFinalize(this);
    }

    protected override Task OnInitializedAsync() => ReadStateAsync();

    /// <summary>Runs once <see cref="State" /> is read, and again when a late answer replaces it.</summary>
    protected virtual void OnStateRead()
    {
    }

    private async Task ReadStateAsync()
    {
        try
        {
            await _reading.ReadAsync(() => SignInService.GetStateAsync(CancellationToken.None), (read, isLate) => InvokeAsync(() => isLate ? ReplaceAsync(read) : ShowAsync(read)));
        }
        catch (RefusedException refused) when (refused.Reason == Refusal.NoConnection)
        {
            IsUnreachable = true;
            _asking?.Dispose();
            _asking = _isDisposed ? null : Clock.CreateTimer(_ => InvokeAsync(ReadAgainAsync), null, ASK_EVERY, Timeout.InfiniteTimeSpan);
        }
    }

    private Task ShowAsync(SignInState read)
    {
        State = read;
        IsUnreachable = false;
        OnStateRead();
        return Task.CompletedTask;
    }

    /// <summary>Takes <paramref name="late" /> in place of the copy read before it; when somebody else or nobody is signed in, or the person became or no longer is a workspace admin, removes the copies and opens the page anew.</summary>
    private async Task ReplaceAsync(SignInState late)
    {
        if (_isDisposed || late == State)
            return;

        if ((late.Person?.Id, late.Person?.IsWorkspaceAdmin) != (State?.Person?.Id, State?.Person?.IsWorkspaceAdmin))
        {
            await Copies.ClearAsync();
            Address.Refresh(forceReload: true);
            return;
        }

        await ShowAsync(late);
        StateHasChanged();
    }

    private async Task ReadAgainAsync()
    {
        if (_isDisposed)
            return;

        await ReadStateAsync();
        StateHasChanged();
    }
}
