namespace Hasana.Application.Filtering;

/// <summary>What became of the Expected deliverables of a task that are needed.</summary>
public enum ExpectedOutcome
{
    /// <summary>At least one is not delivered.</summary>
    SomeMissing,

    /// <summary>There is at least one, and each is delivered.</summary>
    AllDelivered,
}
