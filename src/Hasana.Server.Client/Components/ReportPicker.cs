using Hasana.Application.Reports;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Reports;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Components;

/// <summary>Finds Reports by the names of their team, project or portfolio and lets the person pick one.</summary>
public sealed class ReportPicker : SearchPickerBase<ReportLink>
{
    [Inject]
    private IStringLocalizer<Strings> Localizer { get; set; } = null!;

    protected override string KeyOf(ReportLink item) => item.Key;

    protected override string NameOf(ReportLink item) => item.Name;

    protected override string? DetailOf(ReportLink item) => item.DetailIn(Localizer);

    protected override RenderFragment NoMatch(string text) => Localizer.WithUserText("ReportPickerNoMatch", text);
}
