using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Hasana.Server.Client.Offline;

namespace Hasana.Server.Client.Reading;

/// <summary>A read of what a screen shows, whose answers <see cref="RecentAnswers" /> keeps and may take from what it kept before.</summary>
/// <param name="newSince">The clock's timestamp from which on an answer asked for is new enough to take without asking.</param>
public sealed class RecentReading(long newSince)
{
    private static readonly AsyncLocal<RecentReading?> CURRENT = new();

    /// <summary>The reading that the calls the current method makes from here on belong to; null for none.</summary>
    internal static RecentReading? Current
    {
        get => CURRENT.Value is { _isOver: false } reading ? reading : null;
        set => CURRENT.Value = value;
    }

    private readonly List<Func<Task<bool>>> _renewals = [];
    private bool _isOver;
    private bool _isWatched;

    /// <summary>The clock's timestamp from which on an answer that was read ahead is taken as if it was asked for now, as long as <see cref="ReadSince" /> can still tell of it.</summary>
    public long AheadSince { get; init; } = newSince;

    /// <summary>The clock's timestamp when the oldest answer taken as new was asked for, after which any change is to be told of.</summary>
    public long ReadSince { get; private set; } = newSince;

    /// <summary>The clock's timestamp from which on an answer asked for is new enough to take without asking.</summary>
    public long NewSince { get; } = newSince;

    /// <summary>Whether an answer asked for before <see cref="NewSince" /> is taken too, and asked for anew.</summary>
    public bool CanShowOlder { get; init; }

    /// <summary>Whether it is for something the person has not opened yet, which any answer kept will do for.</summary>
    public bool IsAhead { get; init; }

    /// <summary>Whether an answer that Hasana took too long for has been waited for already.</summary>
    public bool IsOverdue { get; private set; }

    /// <summary>What Hasana is asked after.</summary>
    public Task WhenReady { get; init; } = Task.CompletedTask;

    /// <summary>Whether an older answer stood in for one asked for anew.</summary>
    public bool IsRenewing => _renewals.Count > 0;

    /// <summary>What <paramref name="read" /> is answered with; <paramref name="showNewer" /> runs later if that was an older answer and Hasana now answers something else.</summary>
    public async Task<TResult> RunAsync<TResult>(Func<Task<TResult>> read, Action<TResult> showNewer)
    {
        TResult answer = await RunAsync(read);
        if (IsRenewing)
            _ = ShowNewerAsync();

        return answer;

        async Task ShowNewerAsync()
        {
            if (await HasNewerAsync())
                showNewer(await Again().RunAsync(read));
        }
    }

    /// <summary>A reading of the same after <see cref="HasNewerAsync" />, which takes nothing older and does not wait again for what took too long.</summary>
    public RecentReading Again() => new(NewSince) { IsOverdue = IsOverdue };

    /// <summary>What <see cref="ReadSince" /> is by now, for a watch that begins with it and so keeps it from going back any further.</summary>
    public long WatchSince()
    {
        _isWatched = true;
        return ReadSince;
    }

    /// <summary>Has later calls belong to no reading.</summary>
    public void End() => _isOver = true;

    /// <summary>Asks anew for everything taken from before, once what was read had its turn to show; whether any of it is answered otherwise now, not in time or not at all.</summary>
    public async Task<bool> HasNewerAsync()
    {
        await Task.Yield();
        await WhenReady;
        CopyReading asked = CopyReading.Start();
        try
        {
            return (await Task.WhenAll(_renewals.Select(renewal => renewal()))).Contains(false);
        }
        catch (Exception failure) when (failure is RefusedException or RemoteServiceException)
        {
            return true;
        }
        finally
        {
            asked.End();
            IsOverdue = asked.IsAnswerLate;
        }
    }

    /// <summary>Whether an answer asked for at <paramref name="askedAt" /> is new enough to take without asking; one read ahead moves <see cref="ReadSince" /> back to when it was.</summary>
    internal bool TryTake(long askedAt, bool isAhead)
    {
        if (askedAt >= NewSince)
            return true;

        if (!isAhead || _isWatched || askedAt < AheadSince)
            return false;

        ReadSince = Math.Min(ReadSince, askedAt);
        return true;
    }

    /// <summary>Notes that an older answer stood in for the one that <paramref name="renewal" /> asks for, which tells whether it is still the same.</summary>
    internal void RenewLater(Func<Task<bool>> renewal) => _renewals.Add(renewal);

    private async Task<TResult> RunAsync<TResult>(Func<Task<TResult>> read)
    {
        Current = this;
        TResult answer = await read();
        End();
        return answer;
    }
}
