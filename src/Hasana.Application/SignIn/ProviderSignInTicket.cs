using Hasana.Application.Agents;

namespace Hasana.Application.SignIn;

/// <summary>What Hasana checks the provider's answer against when the browser comes back.</summary>
public sealed record ProviderSignInTicket
{
    /// <summary>How long a browser has to come back from the provider.</summary>
    public static readonly TimeSpan LIFETIME = TimeSpan.FromMinutes(10);

    /// <summary>The issuer of the provider the browser was sent to.</summary>
    public required string Issuer { get; init; }

    /// <summary>The state sent with the browser, which the provider sends back unchanged.</summary>
    public required string State { get; init; }

    /// <summary>The nonce sent with the browser, which the provider puts in the ID token.</summary>
    public required string Nonce { get; init; }

    /// <summary>The PKCE code verifier whose challenge was sent with the browser.</summary>
    public required string CodeVerifier { get; init; }

    /// <summary>The address the provider was asked to send the browser back to.</summary>
    public required string CallbackAddress { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>The path to go to once signed in, or null for none.</summary>
    public string? ReturnPath { get; init; }

    /// <summary>The agent approval the sign-in finishes, or null for a sign-in that starts a session.</summary>
    public AgentApproval? Approval { get; init; }
}
