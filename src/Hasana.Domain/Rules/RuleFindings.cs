namespace Hasana.Domain.Rules;

/// <summary>What looking a <see cref="Rule" /> over found.</summary>
/// <param name="Missing">Why the Rule cannot use each thing it names and cannot use, by the thing's kind and id.</param>
public sealed record RuleFindings(RuleHealth Health, IReadOnlyDictionary<(RuleThing Thing, long Id), RuleFaultReason> Missing);
