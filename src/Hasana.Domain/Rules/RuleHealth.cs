namespace Hasana.Domain.Rules;

/// <summary>How far a <see cref="Rule" /> works with what it names, best first.</summary>
public enum RuleHealth
{
    /// <summary>Nothing it names is gone.</summary>
    Works,

    /// <summary>Something an action needs is gone; the Rule runs and skips that action.</summary>
    SkipsActions,

    /// <summary>Something its trigger or a condition, one of a Branch included, names is gone; the Rule does not run.</summary>
    Stops,
}
