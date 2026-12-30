namespace Hasana.Server.Client.Components;

/// <summary>An action dropped at another place of its list, both counted from 0.</summary>
/// <param name="Branch">The Branch whose list it is; null for the Rule's own.</param>
public readonly record struct RuleActionDrop<TBranch>(TBranch? Branch, int From, int To) where TBranch : class;
