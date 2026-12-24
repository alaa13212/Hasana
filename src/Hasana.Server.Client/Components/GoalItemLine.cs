using Hasana.Domain.Goals;

namespace Hasana.Server.Client.Components;

/// <summary>What a <see cref="GoalItemSection{TRow}" /> needs of each item connected to a goal: what it is, its name, its page and its weight.</summary>
public sealed record GoalItemLine(GoalItem Item, string Name, string Href, int Weight)
{
    /// <summary>What the element ids of the item's row end with.</summary>
    public string Key => $"{Item.Kind}-{Item.Id}".ToLowerInvariant();
}
