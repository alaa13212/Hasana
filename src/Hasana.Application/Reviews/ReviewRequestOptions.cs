using Hasana.Application.People;
using Hasana.Application.Teams;

namespace Hasana.Application.Reviews;

/// <summary>Who the caller may name to review a task, those among them the owning project requires, the teams they may route through, the Review types the task offers, and whether a GitHub App is connected, so a deliverable may be a pull request.</summary>
public sealed record ReviewRequestOptions(IReadOnlyList<PersonSummary> Candidates, IReadOnlyList<PersonSummary> Required, IReadOnlyList<TeamSummary>? Teams = null, IReadOnlyList<OfferedReviewType>? Types = null, bool IsGitHubConnected = false);
