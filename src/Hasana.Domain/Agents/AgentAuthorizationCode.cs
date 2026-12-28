using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Agents;

/// <summary>A person's approval on its way to the client, which trades it once for tokens.</summary>
[Index(nameof(ExpiresAt))]
public sealed class AgentAuthorizationCode
{
    public const int MAX_CHALLENGE_LENGTH = 128;

    public static readonly TimeSpan LIFETIME = TimeSpan.FromMinutes(1);

    /// <summary>The hash of the code.</summary>
    [Key, StringLength(TokenHashes.LENGTH)] public string Hash { get; set; } = string.Empty;

    public long AgentClientId { get; set; }

    public long PersonId { get; set; }

    [StringLength(RedirectAddress.MAX_LENGTH)] public string ReturnAddress { get; set; } = string.Empty;

    /// <summary>The PKCE S256 challenge the client's verifier has to answer.</summary>
    [StringLength(MAX_CHALLENGE_LENGTH)] public string CodeChallenge { get; set; } = string.Empty;

    public AgentAccess Access { get; set; }

    [StringLength(AgentConnection.MAX_RESOURCE_LENGTH)] public string Resource { get; set; } = string.Empty;

    /// <summary>How the person signed in to the session they approved the client in.</summary>
    public SignInMethod SignInMethod { get; set; }

    /// <summary>The <see cref="Person.SessionVersion" /> of the session they approved the client in.</summary>
    public int SessionVersion { get; set; }

    public string? EncryptedProviderToken { get; set; }

    /// <summary>The issuer of the provider that gave <see cref="EncryptedProviderToken" />; null when the code holds none or its giver is not on record.</summary>
    [StringLength(SignInProvider.MAX_ISSUER_LENGTH)] public string? ProviderIssuer { get; set; }

    /// <summary>When the groups the person's roles were last set from were read, as the provider sent them for the session they approved the client in; null when they were not.</summary>
    public DateTimeOffset? GroupsReadAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>The connection the code was traded for; null while it is unused.</summary>
    public long? ConnectionId { get; set; }

    public AgentClient AgentClient { get; set; } = null!;

    public Person Person { get; set; } = null!;

    public AgentConnection? Connection { get; set; }
}
