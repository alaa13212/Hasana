using System.Globalization;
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

    protected override string KeyOf(SearchSuggestion item) => item.Id.ToString(CultureInfo.InvariantCulture);

    protected override string NameOf(SearchSuggestion item) => item.Name;

    protected override string? DetailOf(SearchSuggestion item) => item.Detail;

    protected override RenderFragment NoMatch(string text) => Localizer.WithUserText("TaskPickerNoMatch", text);
}
