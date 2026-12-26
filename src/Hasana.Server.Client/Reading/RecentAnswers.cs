using System.Text.Json;
using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Reading;

/// <summary>Sends calls through <paramref name="server" /> and keeps in memory what the latest <see cref="RecentReading" />s were answered with, which later ones are given at once while Hasana is asked anew. A call that may change something forgets it all.</summary>
public sealed class RecentAnswers(IRemoteServiceInvoker server, TimeProvider clock) : IRemoteServiceInvoker
{
    /// <summary>How much text of answers is kept; the oldest go first.</summary>
    public const int MOST_BYTES = 4_000_000;

    /// <summary>How long after it was asked for an answer is still given.</summary>
    public static readonly TimeSpan LIFETIME = TimeSpan.FromMinutes(10);

    private readonly Dictionary<string, KeptAnswer> _kept = new();

    /// <summary>Grows as a call that may change something begins and as it ends.</summary>
    private long _changes;

    public async Task<TResult> InvokeAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken)
    {
        if (!ReadRoutes.IsRead(route))
            return await ForgettingAsync(() => server.InvokeAsync<TResult>(route, arguments, cancellationToken));

        if (RecentReading.Current is not { } reading)
            return await server.InvokeAsync<TResult>(route, arguments, cancellationToken);

        EarlyRead read = new(route, arguments);
        if (Find(read.Key) is not { Answer: TResult answer } kept || (kept.AskedAt < reading.NewSince && !reading.CanShowOlder))
        {
            await reading.WhenReady;
            return (await AskAndKeepAsync<TResult>(read, asked => asked.Value, cancellationToken)).Value;
        }

        if (kept.AskedAt < reading.NewSince)
            reading.RenewLater(() => IsStillAsync<TResult>(read, kept));

        return answer;
    }

    public Task InvokeAsync(string route, JsonElement[] arguments, CancellationToken cancellationToken) =>
        ForgettingAsync(async () =>
        {
            await server.InvokeAsync(route, arguments, cancellationToken);
            return true;
        });

    private async Task<TResult> ForgettingAsync<TResult>(Func<Task<TResult>> change)
    {
        Forget();
        try
        {
            return await change();
        }
        finally
        {
            Forget();
        }
    }

    private void Forget()
    {
        _changes++;
        _kept.Clear();
    }

    private KeptAnswer? Find(string key) => _kept.GetValueOrDefault(key) is { } kept && clock.GetElapsedTime(kept.AskedAt) <= LIFETIME ? kept : null;

    /// <summary>Asks for <paramref name="read" /> anew; whether Hasana still answers with the same text as in <paramref name="kept" />.</summary>
    private async Task<bool> IsStillAsync<TResult>(EarlyRead read, KeptAnswer kept)
    {
        bool isSame = false;
        await AskAndKeepAsync<JsonElement>(read, answer =>
        {
            isSame = answer.Json is { } json && kept.Json.Span.SequenceEqual(json.Span);
            return isSame ? kept.Answer : answer.Value.Deserialize<TResult>(RemoteJson.OPTIONS);
        }, CancellationToken.None);
        return isSame;
    }

    /// <summary>Asks for <paramref name="read" /> and keeps what <paramref name="valueOf" /> makes of the answer.</summary>
    private async Task<RemoteAnswer<TResult>> AskAndKeepAsync<TResult>(EarlyRead read, Func<RemoteAnswer<TResult>, object?> valueOf, CancellationToken cancellationToken)
    {
        long changes = _changes;
        long askedAt = clock.GetTimestamp();
        try
        {
            RemoteAnswer<TResult> answer = await server.AskAsync<TResult>(read.Route, read.Arguments, cancellationToken);
            object? value = valueOf(answer);
            if (changes == _changes)
                Keep(read.Key, value is not null && answer.Json is { } json ? new KeptAnswer(value, json, askedAt) : null);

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
    private sealed record KeptAnswer(object Answer, ReadOnlyMemory<byte> Json, long AskedAt);
}
