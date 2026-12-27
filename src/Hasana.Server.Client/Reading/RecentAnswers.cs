using System.Text.Json;
using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Reading;

/// <summary>Sends calls through <paramref name="server" /> and keeps in memory the text that the latest <see cref="RecentReading" />s were answered with, which later ones are given at once, each as an object of its own, while Hasana is asked anew. A call that may change something forgets it all.</summary>
public sealed class RecentAnswers(IRemoteServiceInvoker server, TimeProvider clock) : ForgettingInvokerBase(server)
{
    /// <summary>How much text of answers is kept; the oldest go first.</summary>
    public const int MOST_BYTES = 4_000_000;

    /// <summary>How long after it was asked for an answer is still given.</summary>
    public static readonly TimeSpan LIFETIME = TimeSpan.FromMinutes(10);

    private readonly Dictionary<string, KeptAnswer> _kept = new();

    /// <summary>Grows as a call that may change something begins and as it ends.</summary>
    private long _changes;

    /// <summary>Forgets everything as a live update tells of a change by anybody.</summary>
    public void ForgetAtChange(object? sender, EventArgs args) => Forget();

    protected override async Task<RemoteAnswer<TResult>> ReadAsync<TResult>(EarlyRead read, CancellationToken cancellationToken)
    {
        if (RecentReading.Current is not { } reading)
            return await Server.AskAsync<TResult>(read.Route, read.Arguments, cancellationToken);

        if (Find(read.Key) is not { } kept || (kept.AskedAt < reading.NewSince && !reading.CanShowOlder))
        {
            await reading.WhenReady;
            return await AskAndKeepAsync<TResult>(read, cancellationToken);
        }

        if (kept.AskedAt < reading.NewSince)
            reading.RenewLater(() => IsStillAsync<TResult>(read, kept));

        return new RemoteAnswer<TResult>(JsonSerializer.Deserialize<TResult>(kept.Json.Span, RemoteJson.OPTIONS)!, kept.Json);
    }

    protected override void BeginChange() => Forget();

    protected override void EndChange() => Forget();

    /// <summary>Forgets every answer, also those still to come.</summary>
    private void Forget()
    {
        _changes++;
        _kept.Clear();
    }

    private KeptAnswer? Find(string key) => _kept.GetValueOrDefault(key) is { } kept && clock.GetElapsedTime(kept.AskedAt) <= LIFETIME ? kept : null;

    /// <summary>Asks for <paramref name="read" /> anew; whether Hasana still answers with the same text as in <paramref name="kept" />.</summary>
    private async Task<bool> IsStillAsync<TResult>(EarlyRead read, KeptAnswer kept) =>
        (await AskAndKeepAsync<TResult>(read, CancellationToken.None)).Json is { } json && kept.Json.Span.SequenceEqual(json.Span);

    private async Task<RemoteAnswer<TResult>> AskAndKeepAsync<TResult>(EarlyRead read, CancellationToken cancellationToken)
    {
        long changes = _changes;
        long askedAt = clock.GetTimestamp();
        try
        {
            RemoteAnswer<TResult> answer = await Server.AskAsync<TResult>(read.Route, read.Arguments, cancellationToken);
            if (changes == _changes)
                Keep(read.Key, answer.Json is { } json ? new KeptAnswer(json, askedAt) : null);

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

    /// <summary>An answer that is kept.</summary>
    /// <param name="Json">The text Hasana sent it as.</param>
    /// <param name="AskedAt">The clock's timestamp when it was asked for.</param>
    private sealed record KeptAnswer(ReadOnlyMemory<byte> Json, long AskedAt);
}
