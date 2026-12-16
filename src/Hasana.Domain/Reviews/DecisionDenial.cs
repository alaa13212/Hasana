namespace Hasana.Domain.Reviews;

/// <summary>Why a decision is not taken.</summary>
public enum DecisionDenial
{
    NotTheDecider,

    /// <summary>The request is decided, sent back or withdrawn.</summary>
    NotWaiting,

    /// <summary>The request changed since the decider read it.</summary>
    Changed,

    /// <summary>The round offers no such option.</summary>
    UnknownOption,

    /// <summary>The Review type the request was asked with leaves declining out.</summary>
    DeclineNotOffered,
}
