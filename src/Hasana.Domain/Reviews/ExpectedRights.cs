namespace Hasana.Domain.Reviews;

/// <summary>What a person may do with one Expected deliverable now.</summary>
public readonly record struct ExpectedRights(bool CanChange, bool CanHandOver, bool CanTakeBack, bool CanMarkNotNeeded, bool CanPutBack);
