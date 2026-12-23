using Hasana.Application.Forms;
using Hasana.Application.Projects;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Pages;

/// <summary>A page about one Form, named by its address.</summary>
public abstract class FormPageBase : ActingComponentBase
{
    private string? _toFocus;
    private long _shownFormId;

    /// <summary>The id of the Form.</summary>
    [Parameter]
    public long FormId { get; set; }

    [Inject]
    protected IFormService FormService { get; set; } = null!;

    [Inject]
    protected IStringLocalizer<Strings> Localizer { get; set; } = null!;

    [Inject]
    private IProjectOverviewService OverviewService { get; set; } = null!;

    [Inject]
    private IBrowserElements Elements { get; set; } = null!;

    protected override async Task OnParametersSetAsync()
    {
        bool isOther = _shownFormId != FormId;
        if (isOther)
        {
            _shownFormId = FormId;
            Forget();
        }

        await base.OnParametersSetAsync();
        if (isOther)
            await LoadAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await base.OnAfterRenderAsync(firstRender);
        if (_toFocus is not { } elementId)
            return;

        _toFocus = null;
        await Elements.FocusAsync(elementId);
    }

    /// <summary>Forgets the Form shown before the address named another.</summary>
    protected abstract void Forget();

    /// <summary>Gives focus to the element with this id once the page has rendered.</summary>
    protected void FocusOnceShown(string elementId) => _toFocus = elementId;

    /// <summary>Answers the HTML that <paramref name="markdown" /> shows as.</summary>
    protected Task<string> PreviewAsync(string markdown) => OverviewService.PreviewDescriptionAsync(markdown, CancellationToken.None);
}
