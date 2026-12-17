using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.GitHub;

namespace Hasana.Application.GitHub;

/// <summary>Where a workspace admin wants the app created.</summary>
public sealed class GitHubManifestForm
{
    public const int MAX_ORGANISATION_LENGTH = 100;

    /// <summary>The address of github.com or a GitHub Enterprise Server.</summary>
    [WebAddress(Refusal.InvalidGitHubAddress)]
    public string ServerAddress { get; set; } = GitHubConnection.PUBLIC_SERVER;

    /// <summary>The GitHub organisation to own the app; empty for the admin's own account.</summary>
    [MaxTextLength(Refusal.GitHubOrganisationTooLong, MAX_ORGANISATION_LENGTH)]
    public string Organisation { get; set; } = string.Empty;
}
