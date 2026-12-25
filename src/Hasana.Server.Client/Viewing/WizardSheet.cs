using Hasana.Application.Refusals;
using Hasana.Application.WizardRounds;
using Hasana.Domain.WizardRounds;
using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Viewing;

/// <summary>The reader's own answers to one Wizard round on the screen, saved one at a time as they are given; what is not saved yet stands over what the server holds.</summary>
public sealed class WizardSheet(long attachmentId, IWizardRoundService rounds, TimeProvider clock, ILogger logger) : IDisposable
{
    /// <summary>How long saving one answer, or finishing, may take.</summary>
    public static readonly TimeSpan SAVE_LIMIT = TimeSpan.FromSeconds(20);

    /// <summary>How long after a failed save the next try is.</summary>
    private static readonly TimeSpan RETRY = TimeSpan.FromSeconds(5);

    /// <summary>How long leaving the round waits for a save.</summary>
    private static readonly TimeSpan SETTLE_LIMIT = TimeSpan.FromSeconds(2);

    /// <summary>Raised when an answer was given, saved or not saved.</summary>
    public event EventHandler? Changed;

    private readonly Dictionary<(string QuestionId, string? LineId), WizardReply> _unsaved = new();
    private readonly TypingPause _pause = new();
    private Task _saving = Task.CompletedTask;
    private WizardReplies _stored = new([]);
    private CancellationTokenSource? _retry;
    private int _refusals;

    /// <summary>The answers as they show.</summary>
    public WizardReplies Replies { get; private set; } = new([]);

    /// <summary>Whether the last try to save failed and what it held still waits.</summary>
    public bool IsNotSaved { get; private set; }

    /// <summary>Why the server took back the last answer; null when it did not.</summary>
    public Refusal? Refused { get; private set; }

    /// <summary>How many answers were given or saved so far, by which an older read is known.</summary>
    public int Edits { get; private set; }

    /// <summary>Whether every answer given is saved.</summary>
    public bool IsSaved => _unsaved.Count == 0;

    /// <summary>Whether an answer was given after the server's were last shown.</summary>
    public bool IsChangedSinceShown { get; private set; }

    public void Dispose()
    {
        _pause.Dispose();
        CancelRetry();
    }

    /// <summary>Shows <paramref name="stored" />, the answers the server holds, under those not saved yet.</summary>
    public void Show(IEnumerable<WizardReply> stored)
    {
        _stored = new WizardReplies(stored);
        WizardReplies replies = new(_stored.All);
        foreach (WizardReply reply in _unsaved.Values)
            replies.Set(reply);

        Replies = replies;
        IsChangedSinceShown = false;
    }

    /// <summary>Gives <paramref name="reply" /> and saves it at once.</summary>
    public Task AnswerAsync(WizardReply reply)
    {
        Take(reply);
        return SaveAsync();
    }

    /// <summary>Gives <paramref name="reply" />, still being typed, and saves it once the typing pauses.</summary>
    public async Task TypeAsync(WizardReply reply)
    {
        Take(reply);
        if (await _pause.WaitAsync(clock))
            await SaveAsync();
    }

    /// <summary>Saves what is not saved yet, after a save under way, and again later while the server is not reached; whether it took every answer.</summary>
    public async Task<bool> SaveAsync()
    {
        _pause.Cancel();
        CancelRetry();
        int refusals = _refusals;
        Task before = _saving;
        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _saving = done.Task;
        try
        {
            await before;
            while (_unsaved.Count > 0 && await TrySendAsync(_unsaved.First().Value))
            {
            }
        }
        finally
        {
            done.SetResult();
        }

        if (!IsSaved)
            _ = RetryAsync();

        Changed?.Invoke(this, EventArgs.Empty);
        return IsSaved && refusals == _refusals;
    }

    /// <summary>Saves what is not saved yet before the round is left, without waiting long; whether nothing is left.</summary>
    public async Task<bool> SettleAsync()
    {
        try
        {
            if (!IsSaved)
                await SaveAsync().WaitAsync(SETTLE_LIMIT, clock);
        }
        catch (TimeoutException)
        {
        }

        return IsSaved;
    }

    private async Task RetryAsync()
    {
        CancelRetry();
        _retry = new CancellationTokenSource();
        try
        {
            await Task.Delay(RETRY, clock, _retry.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        await SaveAsync();
    }

    private void CancelRetry()
    {
        _retry?.Cancel();
        _retry?.Dispose();
        _retry = null;
    }

    /// <summary>Puts <paramref name="given" /> on the screen as the person's own, unless it says what their Agent's answer there says.</summary>
    private void Take(WizardReply given)
    {
        WizardReply shown = Replies.Of(given.QuestionId, given.LineId);
        WizardReply reply = given with { IsByAgent = shown.IsByAgent && given.SaysSameAs(shown) };
        Edits++;
        IsChangedSinceShown = true;
        Refused = null;
        _unsaved[(reply.QuestionId, reply.LineId)] = reply;
        Replies.Set(reply);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Sends <paramref name="reply" />; false when the server was not reached. One it refuses gives way to what the server holds.</summary>
    private async Task<bool> TrySendAsync(WizardReply reply)
    {
        (string, string?) key = (reply.QuestionId, reply.LineId);
        using CancellationTokenSource limit = new(SAVE_LIMIT, clock);
        try
        {
            await rounds.AnswerAsync(WizardAnswerForm.Of(attachmentId, reply), limit.Token).WaitAsync(limit.Token);
            _stored.Set(reply);
        }
        catch (RefusedException refused)
        {
            Refused = refused.Reason;
            _refusals++;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Wizard rounds: an answer to AttachmentId={AttachmentId} was not saved and is kept on the screen.", attachmentId);
            IsNotSaved = true;
            return false;
        }

        IsNotSaved = false;
        Edits++;
        if (_unsaved.GetValueOrDefault(key) == reply)
        {
            _unsaved.Remove(key);
            Replies.Set(_stored.Of(reply.QuestionId, reply.LineId));
        }

        return true;
    }
}
