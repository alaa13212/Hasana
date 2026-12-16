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

    private static readonly TimeSpan RETRY = TimeSpan.FromSeconds(5);

    private long _changes;
    private long _reads;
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
        Schedule(wait > TimeSpan.Zero ? wait : TimeSpan.Zero);
    }

    /// <summary>Saves what changed now, after any save already on its way.</summary>
    public Task SaveAsync()
    {
        CancelWait();
        return _saving = SaveNextAsync(_saving);
    }

    /// <summary>Stops saving and waits for the save on its way.</summary>
    public Task HoldAsync()
    {
        IsHeld = true;
        _changes++;
        CancelWait();
        return _saving;
    }

    public void Resume()
    {
        IsHeld = false;
        _noticed = _standing;
        Notice();
    }

    /// <summary>Runs <paramref name="post" /> with saving held, resuming when it fails; the caller resumes once the editor is emptied.</summary>
    public async Task PostAsync(Func<Task> post)
    {
        await HoldAsync();
        try
        {
            await post();
        }
        catch
        {
            Resume();
            throw;
        }
    }

    /// <summary>Saves first, which ties every uploaded file to the draft, then throws it away and lets <paramref name="reset" /> empty the editor.</summary>
    public async Task DiscardAsync(DraftQuery query, Action reset)
    {
        await SaveAsync();
        await HoldAsync();
        try
        {
            await drafts.DiscardDraftAsync(query, CancellationToken.None);
            reset();
        }
        finally
        {
            Resume();
        }
    }

    /// <summary>Shows what was done to the draft elsewhere, null once it is gone, unless something is typed, saved or posted here meanwhile.</summary>
    public async Task FollowAsync(DraftQuery query, Action<DraftView?> show)
    {
        await _saving;
        if (IsHeld || IsChanged)
            return;

        (long, long) asked = (++_reads, _changes);
        FoundDraft found = await drafts.GetDraftAsync(query, CancellationToken.None);
        if (IsHeld || IsChanged || asked != (_reads, _changes))
            return;

        if (found.Draft is not null || Version > 0)
            show(found.Draft);
    }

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
        _changes++;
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
            Schedule(RETRY);
            return;
        }

        await onSaved();
    }

    private void Schedule(TimeSpan wait)
    {
        CancelWait();
        _wait = new CancellationTokenSource();
        _ = SaveAfterAsync(wait, _wait.Token);
    }

    private void CancelWait()
    {
        _wait?.Cancel();
        _wait?.Dispose();
        _wait = null;
    }
}
