using System.Text.Json;
using Hasana.Application.Drafts;
using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Drafts;

/// <summary>Autosaves one editor as the person's draft, one call at a time, a moment after they stop typing.</summary>
internal sealed class DraftKeeper(IDraftService drafts, TimeProvider clock, Func<SaveDraftForm> snapshot, Func<Task> onSaved) : IAsyncDisposable
{
    /// <summary>How long after the last change the draft is saved.</summary>
    public static readonly TimeSpan IDLE = TimeSpan.FromMilliseconds(1500);

    /// <summary>The longest a change waits while the person keeps typing.</summary>
    public static readonly TimeSpan MAX_WAIT = TimeSpan.FromSeconds(10);

    private string _standing = string.Empty;
    private string _noticed = string.Empty;
    private DateTimeOffset? _changedSince;
    private CancellationTokenSource? _wait;
    private Task _saving = Task.CompletedTask;
    private bool _isStarted;

    /// <summary>The version of the draft the editor shows; 0 when none stands.</summary>
    public long Version { get; private set; }

    /// <summary>Whether saving waits, while the text is being saved, posted or thrown away.</summary>
    public bool IsHeld { get; private set; }

    /// <summary>Whether the editor holds something the server has not been sent.</summary>
    public bool IsChanged => _isStarted && Print(snapshot()) != _standing;

    /// <summary>Takes what the editor holds now as what stands, at <paramref name="version" />.</summary>
    public void Start(long version)
    {
        CancelWait();
        Version = version;
        _standing = Print(snapshot());
        _noticed = _standing;
        _changedSince = null;
        _isStarted = true;
    }

    /// <summary>Stops saving until started again.</summary>
    public void Stop()
    {
        CancelWait();
        _isStarted = false;
        Version = 0;
    }

    /// <summary>Looks at the editor and, when it changed, saves it after a pause.</summary>
    public void Notice()
    {
        if (!_isStarted || IsHeld)
            return;

        string print = Print(snapshot());
        if (print == _noticed)
            return;

        _noticed = print;
        CancelWait();
        if (print == _standing)
        {
            _changedSince = null;
            return;
        }

        DateTimeOffset now = clock.GetUtcNow();
        _changedSince ??= now;
        TimeSpan left = _changedSince.Value + MAX_WAIT - now;
        TimeSpan wait = left < IDLE ? left : IDLE;
        _wait = new CancellationTokenSource();
        _ = SaveAfterAsync(wait > TimeSpan.Zero ? wait : TimeSpan.Zero, _wait.Token);
    }

    /// <summary>Saves what changed now, after any save already on its way.</summary>
    public Task SaveAsync()
    {
        CancelWait();
        return _saving = SaveNextAsync(_saving);
    }

    /// <summary>Stops saving and waits for the save on its way, so that nothing arrives after what the caller does next.</summary>
    public Task HoldAsync()
    {
        IsHeld = true;
        CancelWait();
        return _saving;
    }

    public void Resume()
    {
        IsHeld = false;
        _noticed = _standing;
        Notice();
    }

    /// <summary>Completes once no save is on its way.</summary>
    public Task WaitAsync() => _saving;

    /// <summary>Saves what is left as the editor closes.</summary>
    public async ValueTask DisposeAsync()
    {
        await SaveAsync();
        Stop();
    }

    private static string Print(SaveDraftForm form) =>
        JsonSerializer.Serialize((object[])[form.Text, form.AttachmentIds, form.Links.Select(link => new[] { link.Url, link.Name })]);

    private async Task SaveAfterAsync(TimeSpan wait, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(wait, clock, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await SaveAsync();
    }

    /// <summary>Sends what changed; a draft removed elsewhere stays removed until the person types again.</summary>
    private async Task SaveNextAsync(Task previous)
    {
        await previous;
        if (IsHeld || !IsChanged)
            return;

        SaveDraftForm form = snapshot();
        form.BaseVersion = Version;
        string print = Print(form);
        _changedSince = null;
        try
        {
            Version = await drafts.SaveDraftAsync(form, CancellationToken.None);
            _standing = print;
        }
        catch (RefusedException refused)
        {
            if (refused.Reason != Refusal.DraftGone)
                return;

            Version = 0;
            _standing = print;
        }
        catch (Exception exception) when (exception is HttpRequestException or RemoteServiceException)
        {
            return;
        }

        await onSaved();
    }

    private void CancelWait()
    {
        _wait?.Cancel();
        _wait?.Dispose();
        _wait = null;
    }
}
