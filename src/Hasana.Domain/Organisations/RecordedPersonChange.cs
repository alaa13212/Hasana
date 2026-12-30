namespace Hasana.Domain.Organisations;

/// <summary>What a workspace admin changed for the person with <paramref name="Name" />, as the change list records it.</summary>
public readonly record struct RecordedPersonChange(string Name, RecordedPersonState From, RecordedPersonState To);
