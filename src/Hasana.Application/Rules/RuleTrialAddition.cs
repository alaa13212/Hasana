using Hasana.Application.Refusals;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Rules;

/// <summary>What the action at <paramref name="Position" /> of the whole Rule, counting from 1, would add to the Expected deliverables of the task it is tried on.</summary>
/// <param name="Added">What the items it would add go by, without those the task has already.</param>
/// <param name="HasLeftOut">Whether the task has no room for others.</param>
public sealed record RuleTrialAddition(int Position, IReadOnlyList<ExpectedDeliverableName> Added, bool HasLeftOut)
{
    /// <summary>Why the action would be skipped; null when it would not.</summary>
    public Refusal? SkippedFor { get; init; }

    /// <summary>That the action at <paramref name="position" /> would add what goes by the names in <paramref name="tried" />, and whether others would find no room.</summary>
    public static RuleTrialAddition Of(int position, (IReadOnlyList<ExpectedDeliverableName> Added, bool HasLeftOut) tried) => new(position, tried.Added, tried.HasLeftOut);

    /// <summary>That the action at <paramref name="position" /> would be skipped for <paramref name="reason" />.</summary>
    public static RuleTrialAddition Skipped(int position, Refusal reason) => new(position, [], HasLeftOut: false) { SkippedFor = reason };
}
