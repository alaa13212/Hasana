using System.Text.Json;
using Hasana.Application.Refusals;
using Hasana.Application.Views;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Reading;

/// <summary>Sends calls through <paramref name="server" /> and keeps in memory the text that the latest <see cref="RecentReading" />s were answered with, which later ones are given at once, each as an object of its own, while Hasana is asked anew. A call that may change something forgets it all, but the saved views, which only their own calls change.</summary>
public sealed class RecentAnswers(IRemoteServiceInvoker server, TimeProvider clock) : ForgettingInvokerBase(server)
{
    /// <summary>How much text of answers is kept; the oldest go first.</summary>
    public const int MOST_BYTES = 4_000_000;

    /// <summary>How long after it was asked for an answer is still given.</summary>
    public static readonly TimeSpan LIFETIME = TimeSpan.FromMinutes(10);

    /// <summary>What the routes of the saved views start with.</summary>
    private static readonly string VIEWS = $"{nameof(ISavedViewService)[1..]}/";

    private readonly Dictionary<string, KeptAnswer> _kept = new();

    /// <summary>The reads made ahead that are not answered yet, which nothing changed since.</summary>
    private readonly Dictionary<string, AheadRead> _ahead = new();

    /// <summary>Grows as a call that may change something else than a saved view begins and as it ends.</summary>
    private long _changes;

    /// <summary>Grows as a call that may change a saved view begins and as it ends.</summary>
    private long _viewChanges;

    /// <summary>Grows with each live update.</summary>
    private long _updates;

    /// <summary>Has every answer be asked for anew before it counts, as a live update tells of a change by anybody.</summary>
    public void OutdateAtChange(object? sender, EventArgs args)
    {
        _updates++;
        foreach ((string key, KeptAnswer kept) in _kept)
            _kept[key] = kept with { IsOutdated = true };
    }

    protected override async Task<RemoteAnswer<TResult>> ReadAsync<TResult>(EarlyRead read, CancellationToken cancellationToken)
    {
        if (RecentReading.Current is not { } reading)
            return await Server.AskAsync<TResult>(read.Route, read.Arguments, cancellationToken);

        bool isAwaitedNew = false;
        if ((reading.CanShowOlder || reading.IsAhead) && _ahead.GetValueOrDefault(read.Key) is { } ahead)
        {
            isAwaitedNew = reading.TryTake(ahead.AskedAt, true);
            await Task.WhenAny(ahead.Asking).WaitAsync(cancellationToken);
        }

        if (Find(read.Key) is not { } kept || (!IsNew(kept) && !reading.CanShowOlder && !reading.IsAhead))
        {
            await reading.WhenReady;
            return await (reading.IsAhead ? AskAheadAsync<TResult>(read) : AskAndKeepAsync<TResult>(read, cancellationToken));
        }

        if (!IsNew(kept) && !reading.IsAhead)
            reading.RenewLater(() => IsStillAsync<TResult>(read, kept));

        return new RemoteAnswer<TResult>(JsonSerializer.Deserialize<TResult>(kept.Json.Span, RemoteJson.OPTIONS)!, kept.Json);

        bool IsNew(KeptAnswer answer) => !answer.IsOutdated && (isAwaitedNew || reading.TryTake(answer.AskedAt, answer.IsAhead));
    }

    protected override void BeginChange(string route) => Forget(route);

    protected override void EndChange(string route) => Forget(route);

    private static bool IsOfViews(string text) => text.StartsWith(VIEWS, StringComparison.Ordinal);

    /// <summary>Forgets every answer that the call of <paramref name="route" /> may change, also those still to come.</summary>
    private void Forget(string route)
    {
        if (IsOfViews(route))
            _viewChanges++;
        else
            _changes++;

        foreach (string key in _kept.Keys.Where(key => IsOfViews(key) == IsOfViews(route)).ToList())
            _kept.Remove(key);

        foreach (string key in _ahead.Keys.Where(key => IsOfViews(key) == IsOfViews(route)).ToList())
            _ahead.Remove(key);
    }

    /// <summary>Asks for <paramref name="read" />, which is made ahead, letting whoever needs the answer meanwhile wait for it.</summary>
    private async Task<RemoteAnswer<TResult>> AskAheadAsync<TResult>(EarlyRead read)
    {
        long askedAt = clock.GetTimestamp();
        Task<RemoteAnswer<TResult>> asking = AskAndKeepAsync<TResult>(read, CancellationToken.None);
        _ahead[read.Key] = new AheadRead(asking, askedAt);
        try
        {
            return await asking;
        }
        finally
        {
            if (_ahead.GetValueOrDefault(read.Key)?.Asking == asking)
                _ahead.Remove(read.Key);
        }
    }

    /// <summary>How often answers to <paramref name="read" /> were forgotten.</summary>
    private long ChangesOf(EarlyRead read) => IsOfViews(read.Route) ? _viewChanges : _changes;

    private KeptAnswer? Find(string key) => _kept.GetValueOrDefault(key) is { } kept && clock.GetElapsedTime(kept.AskedAt) <= LIFETIME ? kept : null;

    /// <summary>Asks for <paramref name="read" /> anew; whether Hasana still answers with the same text as in <paramref name="kept" />.</summary>
    private async Task<bool> IsStillAsync<TResult>(EarlyRead read, KeptAnswer kept) =>
        (await AskAndKeepAsync<TResult>(read, CancellationToken.None)).Json is { } json && kept.Json.Span.SequenceEqual(json.Span);

    private async Task<RemoteAnswer<TResult>> AskAndKeepAsync<TResult>(EarlyRead read, CancellationToken cancellationToken)
    {
        bool isAhead = RecentReading.Current is { IsAhead: true };
        long changes = ChangesOf(read);
        long updates = _updates;
        long askedAt = clock.GetTimestamp();
        try
        {
            RemoteAnswer<TResult> answer = await Server.AskAsync<TResult>(read.Route, read.Arguments, cancellationToken);
            if (changes == ChangesOf(read))
                Keep(read.Key, answer.Json is { } json ? new KeptAnswer(json, askedAt, updates != _updates) { IsAhead = isAhead } : null);

            return answer;
        }
        catch (RefusedException)
        {
            Keep(read.Key, null);
            throw;
        }
    }

    /// <summary>Keeps <paramref name="answer" /> in place of the one before; null for none.</summary>
    private void Keep(string key, KeptAnswer? answer)
    {
        _kept.Remove(key);
        if (answer is null || answer.Json.Length > MOST_BYTES)
            return;

        _kept[key] = answer;
        while (_kept.Values.Sum(kept => (long)kept.Json.Length) > MOST_BYTES)
            _kept.Remove(_kept.MinBy(kept => kept.Value.AskedAt).Key);
    }

    /// <summary>A read made ahead at the clock's timestamp <paramref name="AskedAt" />, whose answer is still to come.</summary>
    private sealed record AheadRead(Task Asking, long AskedAt);

    /// <summary>The text <paramref name="Json" /> of an answer asked for at the clock's timestamp <paramref name="AskedAt" />, and whether something may have changed since.</summary>
    private sealed record KeptAnswer(ReadOnlyMemory<byte> Json, long AskedAt, bool IsOutdated)
    {
        /// <summary>Whether it was asked for before anybody opened what it is for.</summary>
        public bool IsAhead { get; init; }
    }
}
