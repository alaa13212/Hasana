using System.Net;
using System.Text.Json;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Offline;

/// <summary>Stores what Hasana answers through <paramref name="server" /> on this device, and answers with it while Hasana cannot be reached.</summary>
public sealed class CopiedReads(IRemoteServiceInvoker server, IConnection connection, IDeviceCopies copies, TimeProvider clock) : IRemoteServiceInvoker
{
    /// <summary>How long Hasana has to answer before a stored copy is shown instead.</summary>
    public static readonly TimeSpan PATIENCE = TimeSpan.FromSeconds(10);

    /// <summary>How long Hasana has for its first answer to this page, from the first call on, before stored copies are shown.</summary>
    public static readonly TimeSpan FIRST_PATIENCE = TimeSpan.FromSeconds(2);

    /// <summary>How long Hasana has to answer anything before the connection counts as lost, for a read that this device may store.</summary>
    public static readonly TimeSpan LOST_AFTER = TimeSpan.FromSeconds(30);

    private DateTimeOffset? _firstAskedAt;

    public async Task InvokeAsync(string route, JsonElement[] arguments, CancellationToken cancellationToken) =>
        await AskAsync(route, async () =>
        {
            await server.InvokeAsync(route, arguments, cancellationToken);
            return true;
        }, cancellationToken);

    public async Task<TResult> InvokeAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken) =>
        (await AskAsync<TResult>(route, arguments, cancellationToken)).Value;

    /// <summary>What the call returned, with the text Hasana sent it as; without text when it is a stored copy.</summary>
    public async Task<RemoteAnswer<TResult>> AskAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken)
    {
        if (StoredRead.Find(route, arguments) is not { } read)
            return await AskAsync(route, () => server.AskAsync<TResult>(route, arguments, cancellationToken), cancellationToken);

        CopyReading? reading = CopyReading.Current;
        DateTimeOffset askedAt = clock.GetUtcNow();
        Task<RemoteAnswer<TResult>>? asked = reading?.Find<TResult>(read);
        Task<RemoteAnswer<TResult>> answer = asked ?? AskAndKeepAsync(read, () => server.AskAsync<TResult>(route, arguments, cancellationToken), cancellationToken);
        reading?.Keep(read, answer);
        try
        {
            return await answer.WaitAsync(asked is null ? PatienceFor(read, askedAt) : TimeSpan.Zero, clock, cancellationToken);
        }
        catch (RefusedException refused) when (refused.Reason == Refusal.NoConnection)
        {
            if (await FindAsync<TResult>(read) is { } copied)
                return new RemoteAnswer<TResult>(copied.Take(), null);

            throw;
        }
        catch (TimeoutException)
        {
            Task watching = asked is null ? WatchAsync(answer, askedAt) : answer;
            if (await FindAsync<TResult>(read) is not { } copied || answer.IsCompleted)
                return await AnswerUnlessLostAsync(answer, watching);

            reading?.NoteLate(answer);
            return new RemoteAnswer<TResult>(copied.Take(), null);
        }
    }

    /// <summary>
    ///     How long to wait for the answer to <paramref name="read" />, asked for at <paramref name="askedAt" />: what is left of
    ///     <see cref="FIRST_PATIENCE" /> until Hasana has answered this page, except for who is signed in when nobody takes a late answer to that; no time for a reading that is overdue.
    /// </summary>
    private TimeSpan PatienceFor(StoredRead read, DateTimeOffset askedAt)
    {
        if (CopyReading.Current is { IsOverdue: true })
            return TimeSpan.Zero;

        DateTimeOffset firstAskedAt = _firstAskedAt ??= askedAt;
        if (connection.AnsweredAt is not null || connection.IsOffline || (read.Route == StoredReads.STATE && CopyReading.Current is null))
            return PATIENCE;

        return Left(firstAskedAt + FIRST_PATIENCE);
    }

    /// <summary>The time until <paramref name="end" />; none once that has passed.</summary>
    private TimeSpan Left(DateTimeOffset end) => end > clock.GetUtcNow() ? end - clock.GetUtcNow() : TimeSpan.Zero;

    /// <summary>Lets <paramref name="answer" />, which nobody waits for any more, fail unnoticed.</summary>
    private static void Ignore(Task answer) => answer.ContinueWith(late => late.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

    /// <summary><paramref name="answer" />, refused for want of a connection when <paramref name="watching" /> for it ends with the connection lost.</summary>
    private async Task<TResult> AnswerUnlessLostAsync<TResult>(Task<TResult> answer, Task watching)
    {
        await Task.WhenAny(answer, watching);
        if (!answer.IsCompleted && connection.IsOffline)
            throw new RefusedException(Refusal.NoConnection);

        return await answer;
    }

    /// <summary>Counts the connection as lost when <paramref name="answer" /> does not come for <see cref="LOST_AFTER" /> and Hasana answered nothing else since <paramref name="askedAt" />.</summary>
    private async Task WatchAsync(Task answer, DateTimeOffset askedAt)
    {
        Ignore(answer);
        await Task.WhenAny(answer, Task.Delay(Left(askedAt + LOST_AFTER), clock));
        if (!answer.IsCompleted)
            LoseUnlessAnsweredSince(askedAt);
    }

    private void LoseUnlessAnsweredSince(DateTimeOffset time)
    {
        if (!(connection.AnsweredAt > time))
            connection.Lose();
    }

    /// <summary>What this device stored for <paramref name="read" />; null when it stored nothing it can read.</summary>
    private async Task<CopiedAnswer<TResult>?> FindAsync<TResult>(StoredRead read) =>
        await copies.FindAsync(read) is { } copy && copy.ReadAnswer<TResult>() is { } answer ? new CopiedAnswer<TResult>(copy.At, answer) : null;

    private async Task<RemoteAnswer<TResult>> AskAndKeepAsync<TResult>(StoredRead read, Func<Task<RemoteAnswer<TResult>>> ask, CancellationToken cancellationToken)
    {
        int clearCount = copies.ClearCount;
        RemoteAnswer<TResult> answer;
        try
        {
            answer = await AskAsync(read.Route, ask, cancellationToken);
        }
        catch (RefusedException refused) when (refused.Reason != Refusal.NoConnection)
        {
            _ = copies.ForgetAsync(read);
            throw;
        }

        if (clearCount == copies.ClearCount)
            _ = StoreAsync(read, answer);

        return answer;
    }

    /// <summary>Stores <paramref name="answer" /> as what Hasana now answers to <paramref name="read" />, for the person it says is signed in.</summary>
    private async Task StoreAsync<TResult>(StoredRead read, RemoteAnswer<TResult> answer)
    {
        byte[] json = answer.Json?.ToArray() ?? JsonSerializer.SerializeToUtf8Bytes(answer.Value, RemoteJson.OPTIONS);
        if (answer.Value is SignInState state)
            await copies.BelongToAsync(state.Person?.Id);

        await copies.KeepAsync(read, new StoredAnswer(json, NamedItems.NamedBy(read, answer.Value)));
    }

    /// <summary>What Hasana answers; refused for want of a connection when it cannot be reached, at once when that is known and the call does not find it out.</summary>
    private async Task<TResult> AskAsync<TResult>(string route, Func<Task<TResult>> ask, CancellationToken cancellationToken)
    {
        if (IsKnownLost(route))
            throw new RefusedException(Refusal.NoConnection);

        DateTimeOffset askedAt = clock.GetUtcNow();
        try
        {
            TResult result = await ask();
            NoteAnswer();
            if (StoredReads.SIGN_INS.Contains(route))
                await copies.ClearAsync();

            return result;
        }
        catch (Exception failure) when (IsUnreachable(failure, cancellationToken))
        {
            if (failure is TaskCanceledException)
                LoseUnlessAnsweredSince(askedAt);
            else
                connection.Lose();

            throw new RefusedException(Refusal.NoConnection);
        }
        catch (RefusedException)
        {
            NoteAnswer();
            throw;
        }
    }

    /// <summary>Whether calling <paramref name="route" /> is of no use, as Hasana cannot be reached and the call is not the one that finds out.</summary>
    private bool IsKnownLost(string route) => connection.IsOffline && route != StoredReads.STATE;

    private void NoteAnswer()
    {
        connection.Answer();
        _ = copies.ConfirmAsync();
    }

    private static bool IsUnreachable(Exception failure, CancellationToken cancellationToken) => failure switch
    {
        HttpRequestException => true,
        TaskCanceledException => !cancellationToken.IsCancellationRequested,
        RemoteServiceException remote => (HttpStatusCode)remote.StatusCode is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout,
        _ => false,
    };

    /// <summary>An answer that this device stored at <paramref name="At" />.</summary>
    private sealed record CopiedAnswer<TResult>(DateTimeOffset At, TResult Answer)
    {
        /// <summary>The answer, noted as a copy for the read under way.</summary>
        public TResult Take()
        {
            CopyReading.Note(At);
            return Answer;
        }
    }
}
