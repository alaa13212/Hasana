using Hasana.Application.Agents;

namespace Hasana.Cli.SignIn;

/// <summary>Keeps the person signed in: hands out access tokens, trades old ones for new ones and ends the connection.</summary>
internal sealed class SignInKeeper(CliHost host)
{
    /// <summary>How long an access token must still work to be used.</summary>
    private static readonly TimeSpan MARGIN = TimeSpan.FromMinutes(1);

    private readonly SignInFile _file = new(host);
    private readonly OAuthRequests _requests = new(host);

    public SavedSignIn SignIn => _file.Read() ?? throw new CliException("You are not signed in. Sign in with: hasana login <address>");

    /// <summary>An access token that works, other than <paramref name="refused" />, which Hasana turned away.</summary>
    public async Task<string> GetAccessTokenAsync(string? refused, CancellationToken cancellationToken)
    {
        if (SignIn is { } current && IsUsable(current, refused))
            return current.AccessToken;

        using IDisposable hold = await _file.HoldAsync(cancellationToken);
        SavedSignIn signIn = SignIn;
        if (IsUsable(signIn, refused))
            return signIn.AccessToken;

        try
        {
            SavedSignIn renewed = await _requests.RefreshAsync(signIn, CancellationToken.None);
            _file.Write(renewed);
            return renewed.AccessToken;
        }
        catch (OAuthException ended) when (ended.Error == OAuthException.INVALID_GRANT)
        {
            _file.Delete();
            throw new CliException($"Your sign-in has ended. Sign in again with: hasana login {signIn.Address}");
        }
        catch (OAuthException refusal)
        {
            throw new CliException($"Hasana did not renew the sign-in: {refusal.Message}");
        }
    }

    /// <summary>Keeps <paramref name="signIn" /> and ends the connection held before it, if any.</summary>
    public async Task ReplaceAsync(SavedSignIn signIn, CancellationToken cancellationToken)
    {
        using IDisposable hold = await _file.HoldAsync(cancellationToken);
        SavedSignIn? former = _file.Read();
        _file.Write(signIn);
        if (former is not null)
            await RevokeAsync(former, cancellationToken);
    }

    /// <summary>Ends the connection in Hasana and forgets the sign-in.</summary>
    public async Task EndAsync(CancellationToken cancellationToken)
    {
        using IDisposable hold = await _file.HoldAsync(cancellationToken);
        SavedSignIn signIn = SignIn;
        _file.Delete();
        await RevokeAsync(signIn, cancellationToken);
        await host.Errors.WriteLineAsync($"Signed out of {signIn.Address}.");
    }

    private bool IsUsable(SavedSignIn signIn, string? refused) => signIn.AccessToken != refused && signIn.ExpiresAt - MARGIN > host.Clock.GetUtcNow();

    /// <summary>Ends the connection of <paramref name="signIn" />, or tells the person how to when Hasana cannot be asked.</summary>
    private async Task RevokeAsync(SavedSignIn signIn, CancellationToken cancellationToken)
    {
        try
        {
            await _requests.RevokeAsync(signIn, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            await host.Errors.WriteLineAsync($"{signIn.Address} could not be told to end the connection: {exception.Message} Revoke \"Hasana CLI\" there under Connected agents.");
        }
    }
}
