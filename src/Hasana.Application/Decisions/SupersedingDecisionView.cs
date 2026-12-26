using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Decisions;

/// <summary>The Recorded decision that supersedes an earlier decision, as "Superseded by" names it.</summary>
public sealed record SupersedingDecisionView(long Id, string What)
{
    /// <summary>The project that records it.</summary>
    public long ProjectId { get; init; }

    /// <summary>The view of the standing decision that supersedes <paramref name="earlier" />, read with those that do, always on its own project; null when none stands.</summary>
    public static SupersedingDecisionView? From(RecordedDecision earlier) => Standing(earlier.SupersededBy);

    /// <summary>The view of the standing decision that supersedes the Decision of <paramref name="request" />, read with those that do; null when none stands or its project is not among <paramref name="readableProjectIds" />, those the reader may read.</summary>
    public static SupersedingDecisionView? From(DecisionRequest request, IReadOnlySet<long> readableProjectIds) =>
        Standing(request.SupersededBy.Where(link => readableProjectIds.Contains(link.Decision.ProjectId)));

    private static SupersedingDecisionView? Standing(IEnumerable<SupersededDecision> links) =>
        links.Select(link => link.Decision).SingleOrDefault(decision => !decision.IsWithdrawn) is { } newer ? new SupersedingDecisionView(newer.Id, newer.What) { ProjectId = newer.ProjectId } : null;
}
