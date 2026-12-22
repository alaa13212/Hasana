using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;

namespace Hasana.Server.Client.Components;

/// <summary>A round of a deliverable being submitted or, with a verdict or a review given on GitHub, answered; <paramref name="IsNumbered" /> when the deliverable has other rounds.</summary>
public sealed record ReviewStep(string Deliverable, ReviewRoundView Round, VerdictView? Verdict = null, VerdictNames? Names = null, GitHubReviewView? GitHubReview = null, bool IsNumbered = false);
