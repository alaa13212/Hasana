using Hasana.Domain.Projects;

namespace Hasana.Application.Decisions;

/// <summary>The Recorded decision that supersedes an earlier decision, as "Superseded by" names it.</summary>
public sealed record SupersedingDecisionView(long Id, string What)
{
    /// <summary>The view of the one standing decision among <paramref name="links" /> read with the decisions that supersede; null when none stands.</summary>
    public static SupersedingDecisionView? From(IEnumerable<SupersededDecision> links) =>
        links.Select(link => link.Decision).SingleOrDefault(decision => !decision.IsWithdrawn) is { } newer ? new SupersedingDecisionView(newer.Id, newer.What) : null;
}
