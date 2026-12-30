namespace Hasana.Application.Rules;

/// <summary>When a Branch of a Rule is tried and how it matches.</summary>
public enum RuleBranchKind
{
    /// <summary>First, by its conditions.</summary>
    If,

    /// <summary>When none before it matched, by its conditions.</summary>
    OtherwiseIf,

    /// <summary>When none before it matched, by itself.</summary>
    Otherwise,
}
