namespace Hasana.Application.Agents;

/// <summary>What a client sent the person to the consent page with, read from the address's query.</summary>
public sealed record AuthorizationQuery
{
    public string? ClientId { get; set; }

    public string? RedirectUri { get; set; }

    public string? ResponseType { get; set; }

    public string? CodeChallenge { get; set; }

    public string? CodeChallengeMethod { get; set; }

    public string? State { get; set; }

    public string? Resource { get; set; }
}
