namespace Hasana.Domain.Reviews;

/// <summary>Who was told last that a review or decision is stalled, in the order it passes from one to the next.</summary>
public enum StallAudience
{
    /// <summary>Nobody, or it is not stalled.</summary>
    Nobody,

    /// <summary>Its Author.</summary>
    Author,

    /// <summary>The leads who ask somebody else in place of a deactivated Author.</summary>
    Leads,
}
