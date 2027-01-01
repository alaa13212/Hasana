using Hasana.Application.Filtering;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Extensions;

/// <summary>The values a condition compares with as the keys of the <see cref="ChecklistItem" />s offered for it.</summary>
public static class FilterPickExtensions
{
    /// <summary>The key of the item for <see cref="FilterCondition.HasNone" />, which starts with a space as no id, enum name or option name does.</summary>
    public const string NONE_KEY = " none";

    /// <summary>The keys of what <paramref name="condition" /> compares with.</summary>
    public static IReadOnlyList<string> PickedKeys(this FilterCondition condition) => condition.HasNone ? [NONE_KEY, .. condition.Values] : condition.Values;

    /// <summary>Has <paramref name="condition" /> compare with what <paramref name="keys" /> stand for and nothing else.</summary>
    public static void Pick(this FilterCondition condition, IReadOnlyList<string> keys)
    {
        condition.HasNone = keys.Contains(NONE_KEY);
        condition.Values = keys.Where(key => key != NONE_KEY).ToList();
    }

    /// <summary>Picks the item of <paramref name="key" /> for <paramref name="condition" />, or takes it off when it is picked.</summary>
    public static void Toggle(this FilterCondition condition, string key)
    {
        IReadOnlyList<string> picked = condition.PickedKeys();
        condition.Pick(picked.Contains(key) ? picked.Where(other => other != key).ToList() : [.. picked, key]);
    }
}
