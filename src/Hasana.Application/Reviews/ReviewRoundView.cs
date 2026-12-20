using Hasana.Application.Attachments;
using Hasana.Application.People;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>A round of a deliverable with who asked for it, its verdicts, the first given first, its attachments, how often they changed and its Review due date.</summary>
public sealed record ReviewRoundView(int Number, PersonSummary Author, DateTimeOffset SubmittedAt, IReadOnlyList<VerdictView> Verdicts, IReadOnlyList<AttachmentView>? Attachments = null, int Revision = 0, DateOnly? DueDate = null, IReadOnlyList<GitHubReviewView>? GitHubReviews = null, bool IsStartedByGitHub = false)
{
    /// <summary>The view of <paramref name="round" />, which needs its author, verdicts with their reviewers and attachments with whoever added them loaded.</summary>
    public static ReviewRoundView From(ReviewRound round, bool canRemove) =>
        new(round.Number, PersonSummary.From(round.Author), round.SubmittedAt,
            round.Verdicts.Select(verdict => VerdictView.From(verdict, round)).ToList(),
            AttachmentView.ListOf(round.Attachments, _ => canRemove), round.Revision, round.DueDate,
            round.GitHubReviews.OrderBy(review => review.At).Select(GitHubReviewView.From).ToList(),
            round.IsStartedByGitHub);
}
