using Hasana.Application.Decisions;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Components;

/// <summary>Finds the earlier decisions of a project, Recorded decisions and task Decisions alike, by their words and lets the person pick one to supersede.</summary>
public sealed class EarlierDecisionPicker : SearchPickerBase<SupersededDecisionView>
{
    [Inject]
    private IStringLocalizer<Strings> Localizer { get; set; } = null!;

    protected override string KeyOf(SupersededDecisionView item) => item.Key.ToString();

    protected override string NameOf(SupersededDecisionView item) => item.What ?? string.Empty;

    protected override string? DetailOf(SupersededDecisionView item) => item.TaskName;

    protected override RenderFragment NoMatch(string text) => Localizer.WithUserText("SupersedePickerNoMatch", text);
}
