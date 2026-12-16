using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>An approval or change request given on GitHub.</summary>
public sealed record GitHubReviewView(string Login, Verdict Kind, DateTimeOffset At);
