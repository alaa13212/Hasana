namespace Hasana.Domain.Organisations;

/// <summary>Whether the organisation had keys before a change to them, and whether it has any after it.</summary>
public readonly record struct RecordedKeysChange(bool HasBefore, bool HasAfter);
