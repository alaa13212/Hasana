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

    public async Task InvokeAsync(string route, JsonElement[] arguments, CancellationToken cancellationToken) =>
        await AskAsync(route, async () =>
        {
            await server.InvokeAsync(route, arguments, cancellationToken);
            return true;
        }, cancellationToken);

    public async Task<TResult> InvokeAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken)
    {
        if (StoredRead.Find(route, arguments) is not { } read)
            return await AskAsync(route, () => server.InvokeAsync<TResult>(route, arguments, cancellationToken), cancellationToken);

        Task<TResult> answer = AskAndKeepAsync(read, () => server.InvokeAsync<TResult>(route, arguments, cancellationToken), cancellationToken);
        try
        {
            return await answer.WaitAsync(PATIENCE, clock, cancellationToken);
        }
        catch (RefusedException refused) when (refused.Reason == Refusal.NoConnection)
        {
            if (await copies.FindAsync(read) is { } copy)
                return Read<TResult>(copy);

            throw;
        }
        catch (TimeoutException)
        {
            if (await copies.FindAsync(read) is not { } copy)
                return await answer;

            Ignore(answer);
            return Read<TResult>(copy);
        }
    }

    private static TResult Read<TResult>(StoredCopy copy)
    {
        CopyReading.Note(copy.At);
        return JsonSerializer.Deserialize<TResult>(copy.Json, RemoteJson.OPTIONS)!;
    }

    /// <summary>Lets <paramref name="answer" />, which nobody waits for any more, fail unnoticed.</summary>
    private static void Ignore(Task answer) => answer.ContinueWith(late => late.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

    private async Task<TResult> AskAndKeepAsync<TResult>(StoredRead read, Func<Task<TResult>> ask, CancellationToken cancellationToken)
    {
        TResult result;
        try
        {
            result = await AskAsync(read.Route, ask, cancellationToken);
        }
        catch (RefusedException refused) when (refused.Reason != Refusal.NoConnection)
        {
            await copies.ForgetAsync(read);
            throw;
        }

        if (result is SignInState state)
            await copies.BelongToAsync(state.Person?.Id);

        await copies.KeepAsync(read, JsonSerializer.Serialize(result, RemoteJson.OPTIONS));
        return result;
    }

    /// <summary>What Hasana answers; refused for want of a connection when it cannot be reached, at once when that is known and the call does not find it out.</summary>
    private async Task<TResult> AskAsync<TResult>(string route, Func<Task<TResult>> ask, CancellationToken cancellationToken)
    {
        if (connection.IsOffline && route != StoredReads.STATE)
            throw new RefusedException(Refusal.NoConnection);

        try
        {
            TResult result = await ask();
            await NoteAnswerAsync();
            return result;
        }
        catch (Exception failure) when (IsUnreachable(failure, cancellationToken))
        {
            connection.Lose();
            throw new RefusedException(Refusal.NoConnection);
        }
        catch (RefusedException)
        {
            await NoteAnswerAsync();
            throw;
        }
    }

    private Task NoteAnswerAsync()
    {
        connection.Answer();
        return copies.ConfirmAsync();
    }

    private static bool IsUnreachable(Exception failure, CancellationToken cancellationToken) => failure switch
    {
        HttpRequestException => true,
        TaskCanceledException => !cancellationToken.IsCancellationRequested,
        RemoteServiceException remote => (HttpStatusCode)remote.StatusCode is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout,
        _ => false,
    };
}
