using Hasana.Domain.Reviews;

namespace Hasana.Domain.Extensions;

/// <summary>Helpers for what a deliverable kind carries.</summary>
public static class DeliverableCarriesExtensions
{
    /// <summary>
    ///     Whether a deliverable carrying <paramref name="carries" /> mirrors a GitHub pull request: it needs a GitHub App and is never
    ///     added, preselected or asked with a Review type.
    /// </summary>
    public static bool IsMirrored(this DeliverableCarries carries) => carries == DeliverableCarries.PullRequest;
}
