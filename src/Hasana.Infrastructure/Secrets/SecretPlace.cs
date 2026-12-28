using Hasana.Domain.Agents;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;

namespace Hasana.Infrastructure.Secrets;

/// <summary>Where a sealed secret is kept: what it is for and, of several kept for the same, whose or which record's it is. It opens in no other place.</summary>
internal sealed record SecretPlace
{
    private const char SEPARATOR = '\n';

    public static readonly SecretPlace ASANA_TOKEN = new("Asana token");
    public static readonly SecretPlace GITHUB_PRIVATE_KEY = new("GitHub private key");
    public static readonly SecretPlace GITHUB_WEBHOOK_SECRET = new("GitHub webhook secret");
    public static readonly SecretPlace PROVIDER_CLIENT_SECRET = new("sign-in provider client secret");
    public static readonly SecretPlace PUSH_PRIVATE_KEY = new("push private key");
    public static readonly SecretPlace SLACK_CLIENT_SECRET = new("Slack client secret");
    public static readonly SecretPlace SLACK_TOKEN = new("Slack token");
    public static readonly SecretPlace TURNSTILE_SECRET = new("Turnstile secret");

    private readonly string _purpose;
    private readonly string _record;

    /// <summary>The text secrets kept here are sealed with, unlike any other place's; a secret sealed with another text no longer opens.</summary>
    public string Binding => _purpose + SEPARATOR + _record;

    private SecretPlace(string purpose, string record = "")
    {
        _purpose = purpose;
        _record = record;
    }

    /// <summary>The authenticator secret of <paramref name="person" />.</summary>
    public static SecretPlace AuthenticatorOf(Person person) => new("authenticator secret", person.Id.ToInvariantString());

    /// <summary>The provider's refresh token held with the authorization code whose <see cref="AgentAuthorizationCode.Hash" /> is <paramref name="codeHash" />.</summary>
    public static SecretPlace ProviderTokenOfCode(string codeHash) => new("provider token of an authorization code", codeHash);

    /// <summary>The provider's refresh token held with the agent connection whose <see cref="AgentConnection.RefreshFamilyHash" /> is <paramref name="familyHash" />.</summary>
    public static SecretPlace ProviderTokenOfConnection(string familyHash) => new("provider token of an agent connection", familyHash);

    /// <summary>The provider's access token held to read the user info of the account <paramref name="subject" />.</summary>
    public static SecretPlace ProviderAccessTokenOf(string subject) => new("provider access token of a sign-in", subject);

    /// <summary>The refresh token given for the one whose <see cref="ProviderTokenTrade.TradedTokenHash" /> is <paramref name="tradedTokenHash" />.</summary>
    public static SecretPlace TokenGivenFor(string tradedTokenHash) => new("provider token given in a trade", tradedTokenHash);
}
