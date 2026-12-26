using Hasana.Application.Refusals;
using Hasana.RemoteService;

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

    /// <summary>The clock's timestamp from which on an answer asked for is new enough to take without asking.</summary>
    public long NewSince => newSince;

    /// <summary>Whether an answer asked for before <see cref="NewSince" /> is taken too, and asked for anew.</summary>
    public bool CanShowOlder { get; init; }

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
                showNewer(await new RecentReading(NewSince).RunAsync(read));
        }
    }

    /// <summary>Has later calls belong to no reading.</summary>
    public void End() => _isOver = true;

    /// <summary>Asks anew for everything taken from before, once what was read had its turn to show; whether any of it is answered otherwise now or could not be read.</summary>
    public async Task<bool> HasNewerAsync()
    {
        await Task.Yield();
        await WhenReady;
        try
        {
            return (await Task.WhenAll(_renewals.Select(renewal => renewal()))).Contains(false);
        }
        catch (Exception failure) when (failure is RefusedException or RemoteServiceException)
        {
            return true;
        }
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
