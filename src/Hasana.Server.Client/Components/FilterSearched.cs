using Hasana.Application.Filtering;

namespace Hasana.Server.Client.Components;

/// <summary>What the words typed in the filter menu are looked for in.</summary>
/// <param name="Setup">The fields and values offered.</param>
/// <param name="PlacedOn">The condition of the filter that more values of a field go to; null for none.</param>
public sealed record FilterSearched(FilterEditorSetup Setup, Func<FilterFieldOption, FilterCondition?> PlacedOn)
{
    /// <summary>The open field, whose values are found before everything else; null for none.</summary>
    public FilterFieldOption? Open { get; init; }
}
