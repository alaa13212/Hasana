using Hasana.Application.Filtering;
using Hasana.Application.Search;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Components;

/// <summary>The values a person may pick for the operator typed last in the search box, and the one the next Enter picks.</summary>
public sealed class SearchValueSuggestions(ISearchService searching, IStringLocalizer<Strings> localizer)
{
    private long _version;

    /// <summary>What the operators stand for: the conditions of the kind the search's filter is of.</summary>
    public TypedConditions Reading { get; set; } = TypedConditions.Tasks;

    /// <summary>The operator and value typed last, when the text ends with one that the kind has; null for none.</summary>
    public SearchToken? Active { get; private set; }

    public IReadOnlyList<SuggestedValue> Items { get; private set; } = [];

    /// <summary>Whether <see cref="Items" /> is complete, so the list may show.</summary>
    public bool IsLoaded { get; private set; }

    /// <summary>The index of the value the next Enter picks; -1 for none.</summary>
    public int Highlighted { get; private set; } = -1;

    /// <summary>Whether the list shows.</summary>
    public bool IsShown => Active is not null && IsLoaded;

    /// <summary>The value the next Enter picks; null for none.</summary>
    public SuggestedValue? HighlightedItem => Active is not null && Highlighted >= 0 && Highlighted < Items.Count ? Items[Highlighted] : null;

    /// <summary>Starts suggesting for <paramref name="token" />, the values that need no lookup at once; null to suggest nothing.</summary>
    public void Start(SearchToken? token)
    {
        Active = token is not null && Reading.IsFor(token.Operator) ? token : null;
        Highlighted = -1;
        Items = Active is null ? [] : StaticItems(Active);
        IsLoaded = Active is not null && Reading.NamedTypeOf(Active.Operator) is null;
    }

    /// <summary>Adds the values <paramref name="token" /> may name to its static ones, which stay alone when the others cannot be read; true when <see cref="Items" /> then holds them.</summary>
    public async Task<bool> LoadAsync(SearchToken token, SearchScope? scope)
    {
        if (Reading.NamedTypeOf(token.Operator) is null)
            return false;

        long version = ++_version;
        bool isRead = false;
        List<SuggestedValue> items = StaticItems(token).ToList();
        SearchSuggestForm form = new() { Operator = token.Operator, Text = token.Value, ProjectId = scope is { Kind: SearchScopeKind.Project } project ? project.Id : null };
        try
        {
            IReadOnlyList<SearchSuggestion> found = await searching.SuggestAsync(form, CancellationToken.None);
            items.AddRange(found.Select(suggestion => new SuggestedValue(suggestion.Name, suggestion.Detail, Reading.ConditionOf(token.Operator, suggestion.Id))));
            isRead = true;
        }
        catch (Exception exception) when (exception.IsUnansweredCall() || exception is OperationCanceledException)
        {
        }

        if (version != _version)
            return false;

        Items = items;
        IsLoaded = isRead || items.Count > 0;
        return true;
    }

    /// <summary>Highlights the next value, or the one before when <paramref name="isUp" />.</summary>
    public void Move(bool isUp) => Highlighted = isUp ? Math.Max(Highlighted - 1, 0) : Math.Min(Highlighted + 1, Items.Count - 1);

    /// <summary>Suggests nothing, and drops any answer still on its way.</summary>
    public void Clear()
    {
        Start(null);
        _version++;
    }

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
