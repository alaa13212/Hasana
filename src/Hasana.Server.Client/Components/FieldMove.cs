namespace Hasana.Server.Client.Components;

/// <summary>A move the person makes in a list of fields: how many places later the field goes, or earlier when negative.</summary>
public readonly record struct FieldMove(long FieldId, int Places);
