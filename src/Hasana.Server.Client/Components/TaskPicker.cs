using Hasana.Application.Search;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Components;

/// <summary>Finds tasks by the words of their names and lets the person pick one.</summary>
public sealed class TaskPicker : SearchPickerBase<SearchSuggestion>
{
    [Inject]
    private IStringLocalizer<Strings> Localizer { get; set; } = null!;

    /// <summary>The key of the words shown when no task matches, which quote what was typed; those of any task unless the tasks to pick from are fewer.</summary>
    [Parameter]
    public string NoMatchKey { get; set; } = "TaskPickerNoMatch";

    protected override string NameOf(SearchSuggestion item) => item.Name;

    protected override string? DetailOf(SearchSuggestion item) => item.Detail;

    protected override RenderFragment NoMatch(string text) => Localizer.WithUserText(NoMatchKey, text);
}
