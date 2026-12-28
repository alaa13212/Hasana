using Hasana.Application.Refusals;
using Hasana.Domain.Extensions;
using Hasana.Domain.GitHub;

namespace Hasana.Application.Validation;

/// <summary>The answer is empty, or the bare address of a GitHub server: its scheme, host and port.</summary>
public sealed class GitHubServerAddressAttribute() : RefusalAttributeBase(Refusal.InvalidGitHubAddress)
{
    public override bool IsValid(object? value) =>
        value is string text && (string.IsNullOrWhiteSpace(text) || text.AsServerAddress() is { Length: <= GitHubConnection.MAX_ADDRESS_LENGTH });
}
