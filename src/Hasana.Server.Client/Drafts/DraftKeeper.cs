using System.Text.Json;
using Hasana.Application.Drafts;
using Hasana.Application.Refusals;
using Hasana.Domain.Drafts;
using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Drafts;

/// <summary>Restores one editor's draft and autosaves it, one call at a time, a moment after the person stops typing.</summary>
public sealed class DraftKeeper(DraftEditor editor, IDraftService drafts, TimeProvider clock) : IAsyncDisposable
{
    /// <summary>How long after the last change the draft is saved.</summary>
    public static readonly TimeSpan IDLE = TimeSpan.FromMilliseconds(1500);

    private static readonly TimeSpan MAX_WAIT = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan RETRY = TimeSpan.FromSeconds(5);

    private long _changes;
    private long _reads;
    private string _standing = string.Empty;
    private string _noticed = string.Empty;
    private DateTimeOffset? _changedSince;
    private CancellationTokenSource? _wait;
    private Task _saving = Task.CompletedTask;
    private IAsyncDisposable? _hiddenWatch;
    private bool _isStarted;
    private bool _isHeld;
    private bool _isDisposed;

    /// <summary>The version of the draft the editor shows; 0 when none stands.</summary>
    public long Version { get; private set; }

    /// <summary>Whether the task closed after the shown draft was started.</summary>
    public bool IsTaskClosedSince { get; private set; }

    /// <summary>Whether the stored draft could not be read, so nothing typed is kept.</summary>
    public bool IsUnread { get; private set; }

    /// <summary>Why the last autosave was refused; null when it was not.</summary>
    public Refusal? NotKept { get; private set; }

    /// <summary>Whether the editor may be typed in: the stored draft is in it, or could not be read.</summary>
    public bool CanTakeTyping => _isStarted || IsUnread;

    /// <summary>Whether a draft stands or the last autosave was refused.</summary>
    public bool IsKeptOrRefused => Version > 0 || NotKept is not null;

    private bool IsChanged => _isStarted && Print(editor.Snapshot()) != _standing;

    /// <summary>Puts the stored draft in the editor, which takes no typing meanwhile.</summary>
    public async Task RestoreAsync()
    {
        Stop();
        FoundDraft found;
        try
        {
            found = await drafts.GetDraftAsync(editor.Query, CancellationToken.None);
        }
        catch (Exception)
        {
            IsUnread = true;
            return;
        }

        Start(0);
        if (found.Draft is { } draft)
            Show(draft);
    }

    /// <summary>Takes what the editor holds now as what stands, at <paramref name="version" />.</summary>
    public void Start(long version)
    {
        CancelWait();
        Version = version;
        _standing = Print(editor.Snapshot());
        _noticed = _standing;
        _changedSince = null;
        _isStarted = true;
        IsUnread = false;
        IsTaskClosedSince = false;
        NotKept = null;
    }

    /// <summary>Takes what the editor was filled with anew as what stands, unless the stored draft is not in yet.</summary>
    public void Restart()
    {
        if (_isStarted)
            Start(0);
    }

    /// <summary>Stops saving until started again.</summary>
    public void Stop()
    {
        CancelWait();
        _isStarted = false;
        IsUnread = false;
        IsTaskClosedSince = false;
        NotKept = null;
        Version = 0;
    }

    /// <summary>Looks at the editor and, when it changed, saves it after a pause.</summary>
    public void Notice()
    {
        if (!_isStarted || _isHeld)
            return;

        string print = Print(editor.Snapshot());
        if (print == _noticed)
            return;

        _noticed = print;
        CancelWait();
        if (print == _standing)
        {
            _changedSince = null;
            NotKept = null;
            return;
        }

        DateTimeOffset now = clock.GetUtcNow();
        _changedSince ??= now;
        TimeSpan left = _changedSince.Value + MAX_WAIT - now;
        TimeSpan wait = left < IDLE ? left : IDLE;
        Schedule(wait > TimeSpan.Zero ? wait : TimeSpan.Zero);
    }

    /// <summary>Saves what is left whenever <paramref name="page" /> is hidden or left.</summary>
    public async Task SaveWhenHiddenAsync(IBrowserDocument page)
    {
        IAsyncDisposable watch = await page.WatchHiddenAsync(SaveAsync);
        if (_isDisposed)
            await watch.DisposeAsync();
        else
            _hiddenWatch = watch;
    }

    /// <summary>Runs <paramref name="post" /> with saving held, resuming when it fails; the caller finishes once the editor shows what stands.</summary>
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

    /// <summary>Takes what the editor holds after a post as what stands, with no draft, and saves again from there.</summary>
    public void Finish()
    {
        Start(0);
        Resume();
    }

    /// <summary>Saves first, which ties every uploaded file to the draft, then throws it away and empties the editor.</summary>
    public async Task DiscardAsync()
    {
        await SaveAsync();
        await HoldAsync();
        try
        {
            await drafts.DiscardDraftAsync(editor.Query, CancellationToken.None);
            Empty();
        }
        finally
        {
            Resume();
        }
    }

    /// <summary>
    ///     Shows what was done to the draft elsewhere, unless something is typed, saved or posted here meanwhile. A draft removed elsewhere
    ///     takes what was typed before with it; what is typed afterwards starts a new one.
    /// </summary>
    public async Task FollowAsync()
    {
        if (!_isStarted)
            return;

        string before = Print(editor.Snapshot());
        await _saving;
        if (_isHeld || !_isStarted)
            return;

        (long, long) asked = (++_reads, _changes);
        FoundDraft found = await drafts.GetDraftAsync(editor.Query, CancellationToken.None);
        if (_isHeld || !_isStarted || asked != (_reads, _changes))
            return;

        if (found.Draft is { } draft)
        {
            if (!IsChanged)
                Show(draft.Version == Version ? draft.Holding(editor.Snapshot().Text) : draft);
        }
        else if (Version > 0)
        {
            if (!IsChanged)
                Empty();
            else
                Forsake(before);
        }
    }

    /// <summary>
    ///     Makes <paramref name="change" /> in what the draft holds now and saves it at once, also after the editor closed. A comment whose
    ///     draft is gone by then is started anew, and a description whose draft is gone stays as it is.
    /// </summary>
    public async Task ChangeLateAsync(Action change)
    {
        await _saving;
        if (_isStarted && !_isHeld && !IsChanged && !await ReadAgainAsync())
            return;

        change();
        await SaveAsync();
    }

    /// <summary>Stops listening to the page and saves what is left as the editor closes.</summary>
    public async ValueTask DisposeAsync()
    {
        _isDisposed = true;
        if (_hiddenWatch is not null)
            await _hiddenWatch.DisposeAsync();

        await SaveAsync();
        CancelWait();
    }

    private static string Print(SaveDraftForm form) =>
        JsonSerializer.Serialize((object[])[form.Text, form.AttachmentIds, form.Links.Select(link => new[] { link.Url, link.Name })]);

    private void Show(DraftView draft)
    {
        editor.Show(draft);
        Start(draft.Version);
        IsTaskClosedSince = draft.IsTaskClosedSince;
    }

    /// <summary>
    ///     Shows the stored draft when it is another than the one shown; one that cannot be read stays as it is shown. False for a description whose
    ///     draft is gone.
    /// </summary>
    private async Task<bool> ReadAgainAsync()
    {
        FoundDraft found;
        try
        {
            found = await drafts.GetDraftAsync(editor.Query, CancellationToken.None);
        }
        catch (Exception)
        {
            return true;
        }

        if (found.Draft is { } draft && draft.Version != Version)
            Show(draft);

        if (found.Draft is not null || Version == 0)
            return true;

        Empty();
        return editor.Query.Kind == DraftKind.Comment;
    }

    private void Empty()
    {
        editor.Empty();
        Start(0);
    }

    private void Resume()
    {
        _isHeld = false;
        _noticed = _standing;
        Notice();
    }

    /// <summary>Lets go of the removed draft, leaving <paramref name="before" />, typed before the removal, unsaved.</summary>
    private void Forsake(string before)
    {
        Version = 0;
        IsTaskClosedSince = false;
        _standing = before;
        _noticed = string.Empty;
        Notice();
    }

    /// <summary>Saves what changed now, after any save already on its way.</summary>
    private Task SaveAsync()
    {
        CancelWait();
        return _saving = SaveNextAsync(_saving);
    }

    /// <summary>Stops saving and waits for the save on its way.</summary>
    private Task HoldAsync()
    {
        _isHeld = true;
        _changes++;
        CancelWait();
        return _saving;
    }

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

    /// <summary>Sends what changed, after <paramref name="previous" />; it never fails.</summary>
    private async Task SaveNextAsync(Task previous)
    {
        await previous;
        if (_isHeld || !IsChanged)
            return;

        SaveDraftForm form = editor.Snapshot();
        form.BaseVersion = Version;
        string print = Print(form);
        _changedSince = null;
        _changes++;
        try
        {
            Version = await drafts.SaveDraftAsync(form, CancellationToken.None);
            _standing = print;
            NotKept = null;
        }
        catch (RefusedException refused)
        {
            NotKept = refused.Reason;
            if (refused.Reason == Refusal.DraftGone)
            {
                Version = 0;
                _standing = print;
                _noticed = print;
            }
        }
        catch (Exception)
        {
            Schedule(RETRY);
            return;
        }

        await editor.Changed();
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
