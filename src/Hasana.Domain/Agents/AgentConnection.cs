using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Agents;

/// <summary>One approval by a person of a client as their agent, with the tokens that agent holds now, kept as hashes.</summary>
[Index(nameof(AccessTokenHash), IsUnique = true)]
[Index(nameof(RefreshFamilyHash), IsUnique = true)]
[Index(nameof(PersonId))]
public sealed class AgentConnection
{
    public const int MAX_RESOURCE_LENGTH = 500;

    /// <summary>How long a connection goes unused before it ends.</summary>
    public static readonly TimeSpan UNUSED_LIFETIME = TimeSpan.FromDays(30);

    /// <summary>How long an access token works.</summary>
    public static readonly TimeSpan ACCESS_TOKEN_LIFETIME = TimeSpan.FromMinutes(30);

    public long Id { get; set; }

    public long PersonId { get; set; }

    public long AgentClientId { get; set; }

    /// <summary>The address the person was sent back to when they approved.</summary>
    [StringLength(RedirectAddress.MAX_LENGTH)] public string ReturnAddress { get; set; } = string.Empty;

    public AgentAccess Access { get; set; }

    /// <summary>The address of the MCP endpoint the tokens are good for.</summary>
    [StringLength(MAX_RESOURCE_LENGTH)] public string Resource { get; set; } = string.Empty;

    public DateTimeOffset ConnectedAt { get; set; }

    /// <summary>When the agent last called, or connected.</summary>
    public DateTimeOffset LastUsedAt { get; set; }

    /// <summary>When the connection was revoked, blocked or otherwise ended; null while it stands.</summary>
    public DateTimeOffset? EndedAt { get; set; }

    [StringLength(TokenHashes.LENGTH)] public string AccessTokenHash { get; set; } = string.Empty;

    public DateTimeOffset AccessExpiresAt { get; set; }

    /// <summary>The hash of the part every refresh token of the connection shares.</summary>
    [StringLength(TokenHashes.LENGTH)] public string RefreshFamilyHash { get; set; } = string.Empty;

    /// <summary>The hash of the part of the one refresh token that is still unused.</summary>
    [StringLength(TokenHashes.LENGTH)] public string RefreshSecretHash { get; set; } = string.Empty;

    /// <summary>How the person signed in to the session they approved the client in.</summary>
    public SignInMethod SignInMethod { get; set; }

    /// <summary>The <see cref="Person.SessionVersion" /> of the session they approved the client in.</summary>
    public int SessionVersion { get; set; }

    /// <summary>The sign-in provider's refresh token the connection is re-checked with, encrypted; null when it holds none.</summary>
    public string? EncryptedProviderToken { get; set; }

    /// <summary>The issuer of the provider that gave <see cref="EncryptedProviderToken" />; null when the connection holds none or its giver is not on record.</summary>
    [StringLength(SignInProvider.MAX_ISSUER_LENGTH)] public string? ProviderIssuer { get; set; }

    /// <summary>When the groups the person's roles were last set from were read, as the provider sent them for this connection or the session it was allowed from; null when they were not.</summary>
    public DateTimeOffset? GroupsReadAt { get; set; }

    public Person Person { get; set; } = null!;

    public AgentClient AgentClient { get; set; } = null!;

    /// <summary>Whether the connection is neither ended nor unused for <see cref="UNUSED_LIFETIME" /> at <paramref name="now" />.</summary>
    public bool IsLive(DateTimeOffset now) => EndedAt is null && now - LastUsedAt < UNUSED_LIFETIME;

    /// <summary>Ends the connection at <paramref name="now" />, forgetting the provider's refresh token.</summary>
    public void End(DateTimeOffset now)
    {
        EndedAt ??= now;
        EncryptedProviderToken = null;
        ProviderIssuer = null;
    }
}
