using Hasana.Application.Forms;
using Hasana.Application.Projects;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Pages;

/// <summary>A page about one Form, named by its address.</summary>
public abstract class FormPageBase : AddressedPageBase<long>
{
    /// <summary>The id of the Form.</summary>
    [Parameter]
    public long FormId { get; set; }

    protected override long Address => FormId;

    [Inject]
    protected IFormService FormService { get; set; } = null!;

    [Inject]
    private IProjectOverviewService OverviewService { get; set; } = null!;

    /// <summary>Answers the HTML that <paramref name="markdown" /> shows as.</summary>
    protected Task<string> PreviewAsync(string markdown) => OverviewService.PreviewDescriptionAsync(markdown, CancellationToken.None);
}
