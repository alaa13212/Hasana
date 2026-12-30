using System.Text.Json;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Saving;

namespace Hasana.Server.Client.Descriptions;

/// <summary>One text that saves itself, such as a description or the title of a Private note, being read or written: saves it, one call at a time, a moment after the person stops typing and again as they leave it.</summary>
public sealed class DescriptionSaver : IUnsentEditor, IAsyncDisposable
{
    // What a save holds besides the text itself, in bytes, at most.
    private const int SAVE_FRAME_BYTES = 1024;

    // The most bytes one character of a text takes in a save.
    private const int MAX_CHARACTER_BYTES = 6;

    /// <summary>How long after the last change the text is saved.</summary>
    public static readonly TimeSpan IDLE = TimeSpan.FromSeconds(2);

    private readonly DescriptionStore _store;
    private readonly DescriptionScreen _screen;
    private readonly SavePause _pause;
    private readonly IDisposable _hold;
    private Guid _editorId = Guid.NewGuid();
    private WrittenOver? _over;
    private string? _standing = string.Empty;
    private SavedDescription? _newer;
    private UnsentText? _kept;
    private string? _claimedText;
    private Task _saving = Task.CompletedTask;
    private int _claimedCount;
    private int _sentCount;
    private int _answeredTurn;
    private bool _isSending;
    private bool _isResumed;
    private bool _isLeaving;
    private bool _isLeaveOwed;

    /// <summary>The text as it is saved, to read.</summary>
    public SavedDescription Shown { get; private set; } = SavedDescription.NONE;

    /// <summary>The text in the editor.</summary>
    public string Text { get; private set; } = string.Empty;

    /// <summary>Whether the text shows in its editor.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Whether the last save failed and nothing was saved since.</summary>
    public bool IsFailing { get; private set; }

    /// <summary>What the last save was refused for; null when it was not refused.</summary>
    public Refusal? Refused { get; private set; }

    /// <summary>Whether the editor holds words the server has not confirmed.</summary>
    public bool IsUnsaved => _isSending || Text != _standing;

    /// <summary>Whether what the server has not confirmed is stored on this device, which sends it once there is a connection.</summary>
    public bool IsKept { get; private set; }

    /// <summary>Whether somebody else changed the text while it waited here, so that the person has to pick one.</summary>
    public bool IsContested => IsKept && Refused == Refusal.DescriptionChangedMeanwhile;

    /// <summary>Whether leaving the page now loses words.</summary>
    public bool IsLostOnLeaving => IsUnsaved && !IsKept;

    /// <summary>Whether closing the page now could lose words: the last save failed, or the text is too long to be sent from a page that closes.</summary>
    public bool IsLostOnClosing => IsLostOnLeaving && (IsFailing || IsTooLongToSendLate);

    private bool IsTooLongToSendLate =>
        Text.Length > (KeptAliveSaveHandler.MAX_BYTES - SAVE_FRAME_BYTES) / MAX_CHARACTER_BYTES
        && JsonSerializer.SerializeToUtf8Bytes(Text).Length > KeptAliveSaveHandler.MAX_BYTES - SAVE_FRAME_BYTES;

    /// <param name="store">Where the text is kept.</param>
    /// <param name="clock">Times the pauses.</param>
    /// <param name="screen">Where it is written.</param>
    public DescriptionSaver(DescriptionStore store, TimeProvider clock, DescriptionScreen screen)
    {
        _store = store;
        _screen = screen;
        _pause = new SavePause(clock, IDLE, SaveAsync);
        _hold = store.Unsent.Hold(store.Place, this);
    }

    /// <summary>Saves what is left and tells that the writer left, once.</summary>
    public async ValueTask DisposeAsync()
    {
        if (IsOpen)
            await LeaveAsync();

        _pause.Dispose();
        _hold.Dispose();
    }

    /// <summary>Takes <paramref name="server" /> as it was just read, which replaces the text in the editor only when all of that is saved.</summary>
    public Task ReadAsync(SavedDescription server)
    {
        if (server.Version < Shown.Version)
            return Task.CompletedTask;

        if (server.Version == Shown.Version)
        {
            Shown = server;
            return Task.CompletedTask;
        }

        _newer = server;
        return TakeNewerAsync();
    }

    /// <summary>Opens the editor on the saved text.</summary>
    public void Open()
    {
        IsOpen = true;
        _isLeaving = false;
        BeginEditor();
        Text = Shown.Description;
        _standing = Text;
    }

    /// <summary>Opens the editor on the text that this device stored for it; false when it stored none.</summary>
    public bool Resume()
    {
        if (IsUnsaved || _store.Unsent.Find(_store.Place) is not { } kept)
            return false;

        IsOpen = true;
        IsKept = true;
        Text = kept.Text;
        _standing = null;
        _isResumed = true;
        _kept = kept;
        _editorId = kept.Turn.EditorId;
        _sentCount = kept.Turn.Number;
        _claimedCount = kept.Turn.Number;
        _claimedText = kept.Text;
        _over = kept.Over;
        Fail(kept.Reason);
        return true;
    }

    public async Task SettleOnAsync(SavedDescription? settled)
    {
        _pause.Cancel();
        if (settled is not null)
            Shown = settled;

        _newer = null;
        IsKept = false;
        _kept = null;
        _over = null;
        IsFailing = false;
        Refused = null;
        Text = Shown.Description;
        _standing = Text;
        if (_store.Place.Kind != UnsentKind.PrivateNoteTitle)
            Close();

        await _screen.Draw();
    }

    /// <summary>Takes <paramref name="text" /> as typed, and saves it after a pause.</summary>
    public async Task ChangeAsync(string text)
    {
        if (text == Text)
            return;

        Text = text;
        if (_isResumed)
            GoOnFromResumed();

        if (!IsUnsaved)
        {
            await SettleAsync();
            return;
        }

        _pause.Await();
        if (_over is not null)
            await KeepAsync();
    }

    /// <summary>Saves what changed now, after any save already on its way.</summary>
    public Task SaveAsync()
    {
        _pause.Cancel();
        return _saving = SaveNextAsync(_saving);
    }

    /// <summary>Saves what is left as the person leaves the text, and closes the editor once all of it is saved, unless they return before that.</summary>
    public Task LeaveAsync()
    {
        _isLeaving = true;
        return SaveAsync();
    }

    /// <summary>Keeps the editor open for the person, who is in the text again.</summary>
    public void Return() => _isLeaving = false;

    /// <summary>Closes the editor of a person who may no longer write, unless it holds words that are not saved.</summary>
    public async Task CloseIfSavedAsync()
    {
        if (!IsOpen)
            return;

        await _screen.Flush();
        if (IsOpen && !IsUnsaved)
            Close();
    }

    /// <summary>Sends what is left at once, without waiting for a save on its way, when the page is closed.</summary>
    public async Task AbandonAsync()
    {
        if (!IsOpen)
            return;

        _pause.Cancel();
        if (!IsUnsaved)
        {
            await EndAsync();
            return;
        }

        _over ??= CurrentOver();
        await KeepAsync();
        await SendAsync(Text, true);
    }

    /// <summary>Puts <paramref name="markdown" /> at the end of the text as it is saved by then, for a file that was sent after the text left the page.</summary>
    public async Task AppendLateAsync(string markdown)
    {
        await _saving;
        if (_store.Append is { } append)
        {
            await append(markdown);
            return;
        }

        Text = (IsUnsaved ? Text : Shown.Description).AppendWord(markdown);
        _over ??= CurrentOver();
        await SendAsync(Text, true);
    }

    /// <summary>Sends what changed, after <paramref name="previous" />; it never fails.</summary>
    private async Task SaveNextAsync(Task previous)
    {
        await previous;
        if (!IsOpen)
            return;

        if (Text == _standing)
            await SettleAsync();
        else if (!await SendAsync(Text, _isLeaving))
        {
            await _screen.Draw();
            return;
        }

        bool isLeft = _isLeaving && Text == _standing;
        if (isLeft)
            Close();

        await _screen.Draw();
        if (isLeft)
            await EndAsync();
    }

    /// <summary>Sends <paramref name="text" />; whether it was saved. A save that fails without an answer is made again after a pause.</summary>
    private async Task<bool> SendAsync(string text, bool isLeaving)
    {
        int turn = ClaimNumber(text);
        _sentCount = turn;
        _isSending = true;
        _pause.Reset();
        try
        {
            SavedDescription saved = await _store.Save(new DescriptionSave(text, isLeaving, new SaveTurn { EditorId = _editorId, Number = turn }) { Over = _over, StartedFrom = _over?.Version ?? Shown.Version });
            if (saved.IsNewer)
                _newer = saved;
            else if (saved.Version >= Shown.Version)
                Shown = saved;

            if (turn < _answeredTurn)
                return true;

            _answeredTurn = turn;
            if (turn == _claimedCount)
                _claimedText = null;

            _standing = text;
            _isLeaveOwed = !isLeaving;
        }
        catch (RefusedException refused) when (refused.Reason != Refusal.NoConnection)
        {
            Fail(refused.Reason);
            if (_over is not null)
                await KeepAsync();

            return false;
        }
        catch (Exception failure)
        {
            _standing = null;
            Fail(null);
            if (failure is RefusedException)
                _over ??= CurrentOver();

            if (_over is not null)
                await KeepAsync();

            _pause.Retry();
            return false;
        }
        finally
        {
            if (turn == _sentCount)
                _isSending = false;
        }

        IsFailing = false;
        Refused = null;
        await TakeNewerAsync();
        await StopWaitingAsync();
        return true;
    }

    /// <summary>The number of the save that says <paramref name="text" />: the last one given while that save was not answered and says the same, else one no save had.</summary>
    private int ClaimNumber(string text)
    {
        if (text != _claimedText)
        {
            _claimedCount++;
            _claimedText = text;
        }

        return _claimedCount;
    }

    /// <summary>Has what is typed from here on count as another editor's, after the save this device stored.</summary>
    private void GoOnFromResumed()
    {
        if (_over is { } over)
            _over = new WrittenOver { Version = over.Version, After = [.. over.After, new SaveTurn { EditorId = _editorId, Number = _claimedCount }] };

        _isResumed = false;
        BeginEditor();
    }

    /// <summary>Has what is typed from here on count as an editor's of its own.</summary>
    private void BeginEditor()
    {
        _editorId = Guid.NewGuid();
        _claimedText = null;
    }

    /// <summary>What stands on the server as far as this editor knows.</summary>
    private WrittenOver CurrentOver() => new() { Version = Shown.Version };

    /// <summary>Stores the text on this device until the server has it.</summary>
    private async Task KeepAsync()
    {
        _kept = new UnsentText
        {
            Place = _store.Place,
            Name = _store.Name(),
            Text = Text,
            Over = _over!,
            Turn = new SaveTurn { EditorId = _editorId, Number = ClaimNumber(Text) },
            Reason = Refused,
        };
        IsKept = await _store.Unsent.KeepAsync(_kept);
    }

    /// <summary>Stores what was typed since the last save, or nothing once the server has all of it.</summary>
    private Task StopWaitingAsync()
    {
        if (_over is null)
            return Task.CompletedTask;

        if (Text != _standing)
        {
            if (_newer is null)
                _over = CurrentOver();

            return KeepAsync();
        }

        _over = null;
        IsKept = false;
        return _kept is null ? Task.CompletedTask : _store.Unsent.ForgetAsync(_kept);
    }

    private void Fail(Refusal? reason)
    {
        IsFailing = true;
        Refused = reason;
    }

    /// <summary>Forgets what waited to be saved.</summary>
    private async Task SettleAsync()
    {
        _pause.Cancel();
        _pause.Reset();
        IsFailing = false;
        Refused = null;
        await StopWaitingAsync();
        await TakeNewerAsync();
    }

    /// <summary>Shows what someone else saved after what is shown, once nothing typed waits to be saved.</summary>
    private async Task TakeNewerAsync()
    {
        if (_newer is not null && IsOpen)
            await _screen.Flush();

        if (_newer is not { } newer)
            return;

        if (newer.Version > Shown.Version || newer is { IsNewer: true } && newer.Version == Shown.Version)
        {
            if (IsUnsaved)
                return;

            Shown = newer;
            Text = newer.Description;
            _standing = Text;
        }

        _newer = null;
    }

    private void Close()
    {
        IsOpen = false;
        _isLeaving = false;
        _pause.Cancel();
    }

    /// <summary>Tells that the writer left the text, unless their last save told it.</summary>
    private async Task EndAsync()
    {
        if (!_isLeaveOwed || _store.Leave is null)
            return;

        _isLeaveOwed = false;
        try
        {
            await _store.Leave();
        }
        catch (Exception)
        {
            _isLeaveOwed = true;
        }
    }
}
