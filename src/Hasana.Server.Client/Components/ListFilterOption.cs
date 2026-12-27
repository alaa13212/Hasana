namespace Hasana.Server.Client.Components;

/// <summary>What the first step of a list's filter menu offers: a field, or one value of it found by its own words.</summary>
/// <param name="Value">The value; null for the field.</param>
public sealed record ListFilterOption(ListFilterField Field, ChecklistItem? Value)
{
    public string Key => Value is null ? Field.Key : $"{Field.Key}-{Value.Key}";
}
