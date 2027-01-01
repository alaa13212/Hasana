using Hasana.Application.Filtering;
using Hasana.Application.Search;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Palette;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Components;

/// <summary>The values a person may pick for the operator typed last in the search box, and the one the next Enter picks.</summary>
public sealed class SearchValueSuggestions(ISearchService searching, IStringLocalizer<Strings> localizer, TimeProvider clock)
{
    private long _version;

    /// <summary>What the operators stand for: the conditions of the kind the search's filter is of.</summary>
    public TypedConditions Reading { get; set; } = TypedConditions.Tasks;

    /// <summary>The operator and value typed last, when the text ends with one that the kind has; null for none.</summary>
    public SearchToken? Active { get; private set; }

    public IReadOnlyList<SuggestedValue> Items { get; private set; } = [];

    /// <summary>Whether the values that need a lookup are still awaited.</summary>
    public bool IsAwaited { get; private set; }

    /// <summary>Whether the values that need a lookup could not be read.</summary>
    public bool DidFail { get; private set; }

    /// <summary>Whether all the results for what was typed are listed after the values.</summary>
    public bool HasResults { get; set; }

    /// <summary>The index of what the next Enter picks, that of the results being the one after the last value; -1 for none.</summary>
    public int Highlighted { get; private set; } = -1;

    /// <summary>Whether values are suggested, awaited and missing ones included.</summary>
    public bool IsShown => Active is not null;

    /// <summary>Whether there is a list to move through.</summary>
    public bool IsListed => IsShown && Count > 0;

    /// <summary>Whether the next Enter opens all the results.</summary>
    public bool IsOnResults => IsShown && HasResults && Highlighted == Items.Count;

    /// <summary>The value the next Enter picks; null for none.</summary>
    public SuggestedValue? HighlightedItem => Active is not null && Highlighted >= 0 && Highlighted < Items.Count ? Items[Highlighted] : null;

    private int Count => Items.Count + (HasResults ? 1 : 0);

    /// <summary>Starts suggesting for <paramref name="token" />, the values that need no lookup at once, and drops any answer still on its way; null to suggest nothing.</summary>
    public void Start(SearchToken? token)
    {
        _version++;
        Active = token is not null && Reading.IsFor(token.Operator) ? token : null;
        Highlighted = -1;
        Items = Active is null ? [] : StaticItems(Active);
        IsAwaited = Active is not null && Reading.NamedTypeOf(Active.Operator) is not null;
        DidFail = false;
    }

    /// <summary>Adds the values <paramref name="token" /> may name to its static ones, which stay alone when the others cannot be read in time; true when <see cref="Items" /> then holds them.</summary>
    public async Task<bool> LoadAsync(SearchToken token, SearchScope? scope)
    {
        if (Reading.NamedTypeOf(token.Operator) is null)
            return false;

        long version = _version;
        bool didFail = false;
        List<SuggestedValue> items = StaticItems(token).ToList();
        SearchSuggestForm form = new() { Operator = token.Operator, Text = token.Value, ProjectId = scope is { Kind: SearchScopeKind.Project } project ? project.Id : null };
        using CancellationTokenSource limit = new(CommandPalette.FIND_LIMIT, clock);
        try
        {
            IReadOnlyList<SearchSuggestion> found = await searching.SuggestAsync(form, limit.Token).WaitAsync(limit.Token);
            items.AddRange(found.Select(suggestion => new SuggestedValue(suggestion.Name, suggestion.Detail, Reading.ConditionOf(token.Operator, suggestion.Id))));
        }
        catch (Exception exception) when (exception.IsUnansweredCall() || exception is OperationCanceledException)
        {
            didFail = true;
        }

        if (version != _version)
            return false;

        Highlighted = IsOnResults ? items.Count : Highlighted;
        Items = items;
        IsAwaited = false;
        DidFail = didFail;
        return true;
    }

    /// <summary>Highlights the next value or the results, or what is before when <paramref name="isUp" />.</summary>
    public void Move(bool isUp) => Highlighted = Math.Min(isUp ? Math.Max(Highlighted - 1, 0) : Highlighted + 1, Count - 1);

    /// <summary>Suggests nothing, and drops any answer still on its way.</summary>
    public void Clear() => Start(null);

    private IReadOnlyList<SuggestedValue> StaticItems(SearchToken token)
    {
        string typed = token.Value.ToLowerInvariant();
        return Reading.ValuesOf(token.Operator)
            .Select(value => (Value: value, Words: localizer.Words(value)))
            .Where(item => typed.Length == 0 || item.Value.Text.Contains(typed, StringComparison.Ordinal) || item.Words.Contains(typed, StringComparison.CurrentCultureIgnoreCase))
            .Select(item => new SuggestedValue(item.Words, null, item.Value.Condition?.Invoke(), item.Value.Words as FilterOf?))
            .ToList();
    }
}
