using Hasana.Application.Attachments;
using Hasana.Application.People;

namespace Hasana.Application.Reviews;

/// <summary>A round of a deliverable with who asked for it, its verdicts, the first given first, its attachments, how often they changed and its Review due date.</summary>
public sealed record ReviewRoundView(int Number, PersonSummary Author, DateTimeOffset SubmittedAt, IReadOnlyList<VerdictView> Verdicts, IReadOnlyList<AttachmentView>? Attachments = null, int Revision = 0, DateOnly? DueDate = null, IReadOnlyList<GitHubReviewView>? GitHubReviews = null, bool IsStartedByGitHub = false);
