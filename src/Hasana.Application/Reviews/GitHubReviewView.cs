using Hasana.Domain.GitHub;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>An approval or change request given on GitHub.</summary>
public sealed record GitHubReviewView(string Login, Verdict Kind, DateTimeOffset At)
{
    public static GitHubReviewView From(IGitHubReview review) => new(review.Login, review.Kind, review.At);
}
