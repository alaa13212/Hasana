namespace Hasana.Server.Client.Components;

/// <summary>Something a list can be narrowed by: its values to pick from and those picked, any of which an item of the list has.</summary>
/// <param name="Key">What tells the field from the others of its list.</param>
/// <param name="Picked">The keys of the values picked; empty for a field that narrows nothing.</param>
public sealed record ListFilterField(string Key, string Name, IconName Icon, IReadOnlyList<ChecklistItem> Values, IReadOnlyList<string> Picked)
{
    /// <summary>The words of the values picked, in the order they are offered.</summary>
    public IReadOnlyList<string> PickedTexts => Values.Where(value => Picked.Contains(value.Key)).Select(value => value.Text).ToList();

    /// <summary>The field with the value <paramref name="key" /> names picked, or taken off when it was.</summary>
    public ListFilterField Toggle(string key) => this with { Picked = Picked.Contains(key) ? Picked.Where(picked => picked != key).ToList() : [.. Picked, key] };
}
