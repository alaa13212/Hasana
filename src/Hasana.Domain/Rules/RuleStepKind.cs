namespace Hasana.Domain.Rules;

/// <summary>A part of a <see cref="Rule" />.</summary>
public enum RuleStepKind
{
    /// <summary>What starts it.</summary>
    Trigger,

    /// <summary>Which tasks it runs on.</summary>
    Conditions,

    /// <summary>Which tasks take one of its Branches.</summary>
    Branch,

    /// <summary>One thing it does.</summary>
    Action,
}
