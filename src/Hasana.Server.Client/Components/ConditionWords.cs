namespace Hasana.Server.Client.Components;

/// <summary>What a condition of a filter says: a field, whose name a person may have typed, then words of the interface, then the values people named.</summary>
public sealed record ConditionWords(string Field, bool IsFieldTyped = false)
{
    public string Words { get; private init; } = string.Empty;

    public IReadOnlyList<string> Values { get; init; } = [];

    public ConditionWords Then(string words) => this with { Words = Words + words };
}
