namespace Hasana.Application.Activity;

/// <summary>One page of a record of changes, such as an item's own or what a person's agents did, newest first.</summary>
/// <param name="HasMore">Whether earlier entries come after <paramref name="Items" />.</param>
public sealed record ActivityPage<TEntry>(IReadOnlyList<TEntry> Items, bool HasMore)
{
    /// <summary>The page with each entry shown as <paramref name="view" /> makes it.</summary>
    public ActivityPage<TView> As<TView>(Func<TEntry, TView> view) => new(Items.Select(view).ToList(), HasMore);

    /// <summary>This page with <paramref name="earlier" />, the one after it, joined on.</summary>
    public ActivityPage<TEntry> Then(ActivityPage<TEntry> earlier) => new([.. Items, .. earlier.Items], earlier.HasMore);
}
