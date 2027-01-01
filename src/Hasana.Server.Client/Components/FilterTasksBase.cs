using System.Globalization;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Components;

/// <summary>Picks the tasks a condition of a filter names, which the server finds by the words typed.</summary>
public abstract class FilterTasksBase : FilterListBase
{
    private readonly Dictionary<long, string?> _names = new();

    [Inject]
    protected IStringLocalizer<Strings> Localizer { get; set; } = null!;

    [Inject]
    private ISearchService Searching { get; set; } = null!;

    /// <summary>The choice of being related to no task.</summary>
    protected ChecklistItem NoneItem => Localizer.NoneItem(FilterValueType.Task);

    protected static string ValueOf(long taskId) => taskId.ToString(CultureInfo.InvariantCulture);

    protected override async Task OnParametersSetAsync()
    {
        List<long> unknown = Condition.NamedIds().Where(id => !_names.ContainsKey(id)).ToList();
        if (unknown.Count == 0)
            return;

        try
        {
            SearchNames names = await Searching.NameAsync(new SearchNameForm { Where = new FilterGroup { Conditions = [Condition] } }, CancellationToken.None);
            foreach (long id in unknown)
                _names[id] = names.NameOf(FilterValueType.Task, id);
        }
        catch (RefusedException)
        {
        }
    }

    /// <summary>The name of the task <paramref name="value" /> is the id of, or the words for one the reader may not read.</summary>
    protected string NameOf(string value) =>
        long.TryParse(value, out long id) && _names.GetValueOrDefault(id) is { } name ? name : Localizer["FilterUnavailable"].Value;

    protected Task<IReadOnlyList<SearchSuggestion>> FindAsync(string text) =>
        Searching.SuggestAsync(new SearchSuggestForm { Operator = SearchOperator.Related, Text = text }, CancellationToken.None);

    protected Task AddAsync(long taskId, string name)
    {
        _names[taskId] = name;
        string value = ValueOf(taskId);
        if (!Condition.Values.Contains(value))
            Condition.Values = [.. Condition.Values, value];

        return OnChanged.InvokeAsync();
    }

    protected Task ToggleNoneAsync()
    {
        Condition.HasNone = !Condition.HasNone;
        return OnChanged.InvokeAsync();
    }

    protected Task RemoveAsync(string value)
    {
        Condition.Values = Condition.Values.Where(existing => existing != value).ToList();
        return OnChanged.InvokeAsync();
    }
}
