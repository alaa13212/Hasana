using Hasana.Application.Filtering;
using Hasana.Application.Views;
using Hasana.Domain.Views;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Hasana.Server.Client.Tests;

/// <summary>A page of a project's tasks that shows only what it last read, with the reading left to the test.</summary>
public sealed class NamedViewProbePage : NamedViewPageBase
{
    /// <summary>The id of the project the page shows.</summary>
    [Parameter]
    public long ProjectId { get; set; }

    /// <summary>What the page asks by besides its filter and sort.</summary>
    [Parameter]
    public string? Extra { get; set; }

    /// <summary>What the page does not ask by.</summary>
    [Parameter]
    public string? Pane { get; set; }

    /// <summary>Answers a load with what the page shows.</summary>
    [Parameter]
    public Func<ProbeLoad, Task<string>> OnRead { get; set; } = null!;

    /// <summary>What the last load answered; null while the page shows nothing.</summary>
    public string? Shown { get; private set; }

    /// <summary>The name of the view the page shows; null for none.</summary>
    public string? ViewName => ActiveView?.Name;

    protected override SavedViewTarget Target => new() { Page = SavedViewPage.Project, ProjectId = ProjectId };

    protected override SavedViewSettings Current => new() { Where = Filter, Sort = Sort, IsSortDescending = IsSortDescending };

    protected override object? AskedBesides => Extra;

    /// <summary>Puts the page back as <paramref name="settings" /> hold it.</summary>
    public Task ResetToAsync(SavedViewSettings settings) => ResetAsync(settings);

    protected override void ShowAfresh()
    {
        base.ShowAfresh();
        Shown = null;
    }

    protected override async Task ReadPageAsync(CancellationToken cancellationToken) =>
        Shown = await OnRead(new ProbeLoad(ProjectId, FilterAddress.Write(Filter), Sort, Extra)).WaitAsync(cancellationToken);

    protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Shown);
}
