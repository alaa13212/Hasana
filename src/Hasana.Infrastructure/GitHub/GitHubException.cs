using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.GitHub;

/// <summary>A call to GitHub did not succeed, for the reason a person is told.</summary>
internal sealed class GitHubException(Refusal reason, string message, Exception? inner = null) : Exception(message, inner)
{
    public Refusal Reason { get; } = reason;
}
