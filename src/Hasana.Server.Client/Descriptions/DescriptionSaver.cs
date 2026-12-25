using System.Text.Json;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Saving;

namespace Hasana.Server.Client.Descriptions;

/// <summary>One description being read or written: saves it, one call at a time, a moment after the person stops typing and again as they leave it.</summary>
public sealed class DescriptionSaver : IAsyncDisposable
{
    // What a save holds besides the text itself, in bytes, at most.
    private const int SAVE_FRAME_BYTES = 1024;

    // The most bytes one character of a text takes in a save.
    private const int MAX_CHARACTER_BYTES = 6;

    /// <summary>How long after the last change the description is saved.</summary>
    public static readonly TimeSpan IDLE = TimeSpan.FromSeconds(2);


    private readonly DescriptionStore _store;
    private readonly Func<Task> _changed;
    private readonly SavePause _pause;
    private string _standing = string.Empty;
    private SavedDescription? _newer;
    private Task _saving = Task.CompletedTask;
    private bool _isSending;
    private bool _isLeaving;
    private bool _isLeaveOwed;

    /// <summary>The description as it is saved, to read.</summary>
    public SavedDescription Shown { get; private set; } = new(string.Empty, string.Empty, -1);

    /// <summary>The Markdown in the editor.</summary>
    public string Text { get; private set; } = string.Empty;

    /// <summary>Whether the description shows in its editor.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Whether the last save failed and nothing was saved since.</summary>
    public bool IsFailing { get; private set; }

    /// <summary>What the last save was refused for; null when it was not refused.</summary>
    public Refusal? Refused { get; private set; }

    /// <summary>Whether the editor holds words the server has not confirmed.</summary>
    public bool IsUnsaved => _isSending || Text != _standing;

    /// <summary>Whether closing the page now could lose words: the last save failed, or the text is too long to be sent from a page that closes.</summary>
    public bool IsLostOnClosing => IsUnsaved && (IsFailing || IsTooLongToSendLate);

    private bool IsTooLongToSendLate =>
        Text.Length > (KeptAliveSaveHandler.MAX_BYTES - SAVE_FRAME_BYTES) / MAX_CHARACTER_BYTES
        && JsonSerializer.SerializeToUtf8Bytes(Text).Length > KeptAliveSaveHandler.MAX_BYTES - SAVE_FRAME_BYTES;

    /// <param name="store">Where the description is kept.</param>
    /// <param name="clock">Times the pauses.</param>
    /// <param name="changed">Draws the description again after a save, or after one failed.</param>
    public DescriptionSaver(DescriptionStore store, TimeProvider clock, Func<Task> changed)
    {
        _store = store;
        _changed = changed;
        _pause = new SavePause(clock, IDLE, SaveAsync);
    }

    /// <summary>Saves what is left and tells that the writer left, once.</summary>
    public async ValueTask DisposeAsync()
    {
        if (IsOpen)
            await LeaveAsync();

        _pause.Dispose();
    }

    /// <summary>Takes <paramref name="server" /> as it was just read, which replaces the text in the editor only when all of that is saved.</summary>
    public void Read(SavedDescription server)
    {
        if (server.Version < Shown.Version)
            return;

        if (server.Version == Shown.Version)
        {
            Shown = server;
            return;
        }

        _newer = server;
        TakeNewer();
    }

    /// <summary>Opens the editor on the saved description.</summary>
    public void Open()
    {
        IsOpen = true;
        _isLeaving = false;
        Text = Shown.Description;
        _standing = Text;
    }

    /// <summary>Takes <paramref name="text" /> as typed, and saves it after a pause.</summary>
    public void Change(string text)
    {
        if (text == Text)
            return;

        Text = text;
        if (!IsUnsaved)
        {
            Settle();
            return;
        }

        _pause.Await();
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
    public void CloseIfSaved()
    {
        if (IsOpen && !IsUnsaved)
            Close();
    }

    /// <summary>Sends what is left at once, without waiting for a save on its way, as the page is closed.</summary>
    public async Task AbandonAsync()
    {
        if (!IsOpen)
            return;

        _pause.Cancel();
        try
        {
            if (IsUnsaved)
                await _store.Save(Text, true);
            else
                await EndAsync();
        }
        catch (Exception)
        {
            _pause.Retry();
        }
    }

    /// <summary>Puts <paramref name="markdown" /> at the end of the description as it is saved now, for a file that was sent after the text left the page.</summary>
    public async Task AppendLateAsync(string markdown)
    {
        await _saving;
        await _store.Save((await _store.Read!()).AppendWord(markdown), true);
    }

    /// <summary>Sends what changed, after <paramref name="previous" />; it never fails.</summary>
    private async Task SaveNextAsync(Task previous)
    {
        await previous;
        if (!IsOpen)
            return;

        string text = Text;
        if (text != _standing && !await SendAsync(text))
        {
            await _changed();
            return;
        }

        bool isLeft = _isLeaving && Text == _standing;
        if (isLeft)
            Close();

        await _changed();
        if (isLeft)
            await EndAsync();
    }

    /// <summary>Sends <paramref name="text" />; whether it was saved.</summary>
    private async Task<bool> SendAsync(string text)
    {
        bool isLeaving = _isLeaving;
        _isSending = true;
        _pause.Reset();
        try
        {
            SavedDescription saved = await _store.Save(text, isLeaving);
            _standing = text;
            _isLeaveOwed = !isLeaving;
            if (saved.Version >= Shown.Version)
                Shown = saved;
        }
        catch (RefusedException refused)
        {
            Fail(refused.Reason);
            return false;
        }
        catch (Exception)
        {
            Fail(null);
            _pause.Retry();
            return false;
        }
        finally
        {
            _isSending = false;
        }

        IsFailing = false;
        Refused = null;
        TakeNewer();
        return true;
    }

    private void Fail(Refusal? reason)
    {
        IsFailing = true;
        Refused = reason;
    }

    /// <summary>Forgets what waited to be saved, as the editor holds what is saved again.</summary>
    private void Settle()
    {
        _pause.Cancel();
        _pause.Reset();
        IsFailing = false;
        Refused = null;
        TakeNewer();
    }

    /// <summary>Shows what someone else saved after what is shown, once nothing typed waits to be saved.</summary>
    private void TakeNewer()
    {
        if (_newer is not { } newer)
            return;

        if (newer.Version > Shown.Version)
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
