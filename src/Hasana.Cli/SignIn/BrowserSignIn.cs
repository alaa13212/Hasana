using System.Buffers.Text;
using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using Hasana.Application.Agents;

namespace Hasana.Cli.SignIn;

/// <summary>Signs the person in through their browser, with an authorization code and PKCE.</summary>
internal sealed class BrowserSignIn(CliHost host, SignInKeeper keeper)
{
    private const int SECRET_BYTES = 32;

    /// <summary>How long the CLI waits for the person to allow it.</summary>
    private static readonly TimeSpan PATIENCE = TimeSpan.FromMinutes(10);

    private readonly OAuthRequests _requests = new(host);

    /// <summary>Signs in to the Hasana at <paramref name="address" />, opening the browser itself when <paramref name="canOpenBrowser" />.</summary>
    public async Task RunAsync(string address, bool canOpenBrowser, CancellationToken cancellationToken)
    {
        string typed = Normalised(address);
        string own = (await _requests.OwnAddressAsync(typed, cancellationToken)).TrimEnd('/');
        if (!string.Equals(typed, own, StringComparison.OrdinalIgnoreCase))
            throw new CliException($"The Hasana at {typed} goes by {own}. If you trust that address, sign in there with: hasana login {own}");
        if (new Uri(own) is { IsLoopback: false } uri && uri.Scheme != Uri.UriSchemeHttps)
            await host.Errors.WriteLineAsync($"Warning: {own} has no https, so others on the network can read the sign-in and your work.");

        try
        {
            await SignInAsync(own, canOpenBrowser, cancellationToken);
        }
        catch (OAuthException refused)
        {
            throw new CliException($"Hasana refused the sign-in: {refused.Message}");
        }
    }

    /// <summary>The root of the Hasana <paramref name="address" /> means: https unless it says otherwise, without the path of the MCP endpoint.</summary>
    private static string Normalised(string address)
    {
        string full = address.Contains("://", StringComparison.Ordinal) ? address : $"https://{address}";
        if (!Uri.TryCreate(full, UriKind.Absolute, out Uri? uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            throw new CliException($"'{address}' is not an address, such as https://hasana.example.com.", CliException.MISUSED);

        string root = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        return root.EndsWith(AgentAddresses.MCP_PATH, StringComparison.Ordinal) ? root[..^AgentAddresses.MCP_PATH.Length] : root;
    }

    private static string NewSecret() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(SECRET_BYTES));

    private static string ConsentAddress(OAuthClient client, SignInAttempt attempt)
    {
        Dictionary<string, string> query = new()
        {
            ["client_id"] = client.ClientId,
            ["redirect_uri"] = attempt.ReturnAddress,
            ["response_type"] = "code",
            ["code_challenge"] = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(attempt.Verifier))),
            ["code_challenge_method"] = "S256",
            ["state"] = attempt.State,
            ["resource"] = client.Address + AgentAddresses.MCP_PATH,
        };
        return $"{client.Address}{AgentAddresses.AUTHORIZE_PATH}?{string.Join('&', query.Select(field => $"{field.Key}={Uri.EscapeDataString(field.Value)}"))}";
    }

    private async Task SignInAsync(string address, bool canOpenBrowser, CancellationToken cancellationToken)
    {
        string state = NewSecret();
        using CallbackListener listener = new(state);
        SignInAttempt attempt = new(NewSecret(), state, listener.Address);
        OAuthClient client = await _requests.RegisterAsync(address, listener.Address, cancellationToken);
        string consent = ConsentAddress(client, attempt);
        await host.Errors.WriteLineAsync($"Allow the CLI in your browser, at:\n{consent}");
        if (canOpenBrowser)
            await OpenBrowserAsync(consent);
        else
            await host.Errors.WriteLineAsync("If the page you are sent back to does not open, paste its address here:");

        Dictionary<string, string> answer = await WaitAsync(listener, !canOpenBrowser, cancellationToken);
        if (answer.TryGetValue("error", out string? error))
            throw new CliException(error == OAuthException.ACCESS_DENIED ? "You did not allow the CLI." : $"Hasana refused the sign-in: {error}");
        if (!answer.TryGetValue("code", out string? code) || (answer.TryGetValue("iss", out string? issuer) && issuer.TrimEnd('/') != address))
            throw new CliException("The browser brought back no answer of this Hasana. Sign in again.");

        SavedSignIn signIn = await _requests.ExchangeAsync(client, new ReturnedCode(code, attempt.ReturnAddress, attempt.Verifier), cancellationToken);
        await keeper.ReplaceAsync(signIn, cancellationToken);
        await host.Errors.WriteLineAsync($"Signed in to {address}. The CLI may {RightsOf(signIn.Scope)} as you.");
    }

    /// <summary>What a sign-in with <paramref name="scope" /> lets the CLI do, in words.</summary>
    private static string RightsOf(string? scope) => scope switch
    {
        AgentScopes.READ_WRITE_REVIEW => "read, change and review",
        AgentScopes.READ_WRITE => "read and change",
        _ => "read",
    };

    /// <summary>The query the browser came back with, or the one of the address the person pasted.</summary>
    private async Task<Dictionary<string, string>> WaitAsync(CallbackListener listener, bool canPaste, CancellationToken cancellationToken)
    {
        if (canPaste)
            _ = Task.Run(() => PasteAsync(listener), cancellationToken);

        try
        {
            return await listener.Answer.WaitAsync(PATIENCE, host.Clock, cancellationToken);
        }
        catch (TimeoutException)
        {
            throw new CliException("Nobody allowed the CLI in time. Sign in again.");
        }
    }

    private async Task PasteAsync(CallbackListener listener)
    {
        while (await host.Input.ReadLineAsync() is { } line)
        {
            if (listener.TryAnswer(line.Trim()))
                return;

            await host.Errors.WriteLineAsync("That is not the address of the page you were sent back to. Paste it again:");
        }
    }

    private async Task OpenBrowserAsync(string address)
    {
        try
        {
            host.OpenBrowser(address);
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            await host.Errors.WriteLineAsync("The browser could not be opened. Open the address yourself.");
        }
    }

    /// <summary>One sign-in: its PKCE verifier, the state its answer must carry and the address the browser comes back to.</summary>
    private readonly record struct SignInAttempt(string Verifier, string State, string ReturnAddress);
}
