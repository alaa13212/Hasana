using System.Text.Json;
using Hasana.Application.Drafts;
using Hasana.Application.Refusals;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Saving;

namespace Hasana.Server.Client.Drafts;

/// <summary>Restores one editor's draft and autosaves it, one call at a time, a moment after the person stops typing.</summary>
public sealed class DraftKeeper : IAsyncDisposable
{
    /// <summary>How long after the last change the draft is saved.</summary>
    public static readonly TimeSpan IDLE = TimeSpan.FromMilliseconds(1500);


    private readonly DraftEditor _editor;
    private readonly IDraftService _drafts;
    private readonly SavePause _pause;
    private long _changes;
    private long _reads;
    private string _standing = string.Empty;
    private string _noticed = string.Empty;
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

    private bool IsChanged => _isStarted && Print(_editor.Snapshot()) != _standing;

    public DraftKeeper(DraftEditor editor, IDraftService drafts, TimeProvider clock)
    {
        _editor = editor;
        _drafts = drafts;
        _pause = new SavePause(clock, IDLE, SaveAsync);
    }

    /// <summary>Puts the stored draft in the editor, which takes no typing meanwhile.</summary>
    public async Task RestoreAsync()
    {
        Stop();
        FoundDraft found;
        try
        {
            found = await _drafts.GetDraftAsync(_editor.Place, CancellationToken.None);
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
        _pause.Cancel();
        Version = version;
        _standing = Print(_editor.Snapshot());
        _noticed = _standing;
        _pause.Reset();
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
        _pause.Cancel();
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

        string print = Print(_editor.Snapshot());
        if (print == _noticed)
            return;

        _noticed = print;
        _pause.Cancel();
        if (print == _standing)
        {
            _pause.Reset();
            NotKept = null;
            return;
        }

        _pause.Await();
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
            await _drafts.DiscardDraftAsync(_editor.Place, CancellationToken.None);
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

        string before = Print(_editor.Snapshot());
        await _saving;
        if (_isHeld || !_isStarted)
            return;

        (long, long) asked = (++_reads, _changes);
        FoundDraft found = await _drafts.GetDraftAsync(_editor.Place, CancellationToken.None);
        if (_isHeld || !_isStarted || asked != (_reads, _changes))
            return;

        if (found.Draft is { } draft)
        {
            if (!IsChanged)
                Show(draft.Version == Version ? draft.Holding(_editor.Snapshot()) : draft);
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
    ///     Makes <paramref name="change" /> in what the draft holds now and saves it at once, also after the editor closed. A draft that is
    ///     gone by then is started anew.
    /// </summary>
    public async Task ChangeLateAsync(Action change)
    {
        await _saving;
        if (_isStarted && !_isHeld && !IsChanged)
            await ReadAgainAsync();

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
        _pause.Dispose();
    }

    private static string Print(SaveDraftForm form) =>
        JsonSerializer.Serialize((object?[])[form.Text, form.Update, form.AttachmentIds, form.Links.Select(link => new[] { link.Url, link.Name })]);

    private void Show(DraftView draft)
    {
        _editor.Show(draft);
        Start(draft.Version);
        IsTaskClosedSince = draft.IsTaskClosedSince;
    }

    /// <summary>Shows the stored draft when it is another than the one shown, or that it is gone; one that cannot be read stays as it is shown.</summary>
    private async Task ReadAgainAsync()
    {
        FoundDraft found;
        try
        {
            found = await _drafts.GetDraftAsync(_editor.Place, CancellationToken.None);
        }
        catch (Exception)
        {
            return;
        }

        if (found.Draft is { } draft && draft.Version != Version)
            Show(draft);
        else if (found.Draft is null && Version > 0)
            Empty();
    }

    private void Empty()
    {
        _editor.Empty();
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
        _pause.Cancel();
        return _saving = SaveNextAsync(_saving);
    }

    /// <summary>Stops saving and waits for the save on its way.</summary>
    private Task HoldAsync()
    {
        _isHeld = true;
        _changes++;
        _pause.Cancel();
        return _saving;
    }

    /// <summary>Sends what changed, after <paramref name="previous" />; it never fails.</summary>
    private async Task SaveNextAsync(Task previous)
    {
        await previous;
        if (_isHeld || !IsChanged)
            return;

        SaveDraftForm form = _editor.Snapshot();
        form.BaseVersion = Version;
        string print = Print(form);
        _pause.Reset();
        _changes++;
        try
        {
            Version = await _drafts.SaveDraftAsync(form, CancellationToken.None);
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
            _pause.Retry();
            return;
        }

        await _editor.Changed();
    }
}
