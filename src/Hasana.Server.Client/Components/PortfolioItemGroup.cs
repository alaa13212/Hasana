using Hasana.Application.Portfolios;

namespace Hasana.Server.Client.Components;

/// <summary>The nested portfolios and projects a portfolio lists that have one option of the Dropdown field it is grouped by, or none of them.</summary>
/// <param name="Key">What tells the group from the others: the option's id, or <see cref="NONE_KEY" />.</param>
/// <param name="IsTyped">Whether a person typed the words that name the group.</param>
public sealed record PortfolioItemGroup(string Key, string Text, bool IsTyped, IReadOnlyList<NestedPortfolioRow> Portfolios, IReadOnlyList<PortfolioProjectRow> Projects) : IItemGroup
{
    /// <summary>The key of the group of items without a value.</summary>
    public const string NONE_KEY = "none";

    public int Count => Portfolios.Count + Projects.Count;
}
