namespace Hasana.Domain.Reviews;

/// <summary>Why somebody may not do something with an Expected deliverable.</summary>
public enum ExpectedDenial
{
    /// <summary>They are neither of the asking side nor dispatch the work of the task's team.</summary>
    ListChangeNotAllowed,

    /// <summary>They may not change the task.</summary>
    TaskChangeNotAllowed,

    /// <summary>They are neither of the asking side, nor dispatch the work of the task's team, nor marked it Not needed.</summary>
    PutBackNotAllowed,

    TaskClosed,

    HandedOver,

    NotNeeded,

    /// <summary>It is handed over by a review.</summary>
    NeedsReview,

    /// <summary>Its Deliverable waits for its review.</summary>
    InReview,
}
