using Hasana.Application.Filtering;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A control that changes the filter in a page's address.</summary>
public abstract class FilterEditingBase : ActingComponentBase
{
    private string? _readText;

    /// <summary>What the control's element ids start with.</summary>
    [Parameter]
    public string Id { get; set; } = FilterBuilder.ID;

    /// <summary>The filter as the page's address writes it; null for none.</summary>
    [Parameter]
    public string? Text { get; set; }

    /// <summary>The project the page shows, whose sections, tags and Custom fields are offered; null for every readable one.</summary>
    [Parameter]
    public long? ProjectId { get; set; }

    /// <summary>Runs with the filter to write into the address, null for none.</summary>
    [Parameter]
    public EventCallback<string?> TextChanged { get; set; }

    [Inject]
    protected ITaskFilterService Filters { get; set; } = null!;

    /// <summary>The filter being changed; null for none.</summary>
    protected FilterGroup? Filter { get; private set; }

    /// <summary>What the filter can be made of; null until it was read once.</summary>
    protected FilterChoices? Choices { get; private set; }

    /// <summary>Whether the last change made the filter larger than one can be, and was left out.</summary>
    protected bool IsTooLarge { get; private set; }

    /// <summary>What the filter narrows.</summary>
    protected FilterOf Of => Filter?.Of ?? FilterOf.Tasks;

    /// <summary>The filter as it was last read from the address or written into it; null for none.</summary>
    protected string? Written => _readText;

    /// <summary>What the editors of the filter offer; null until the choices are read.</summary>
    protected FilterEditorSetup? Setup => Choices is null ? null : new FilterEditorSetup(Choices, ProjectId is not null, Of);

    [Inject]
    private IFilterChoiceMemory Remembered { get; set; } = null!;

    protected override async Task OnParametersSetAsync()
    {
        await base.OnParametersSetAsync();
        if (_readText == Text)
            return;

        _readText = Text;
        Filter = FilterAddress.Read(Text);
        await TakeUpAsync();
    }

    /// <summary>Runs once another filter than the one being changed was in the address.</summary>
    protected virtual Task TakeUpAsync() => Task.CompletedTask;

    /// <summary>Shows the choices known already and reads them anew.</summary>
    protected async Task ReadChoicesAsync(CancellationToken cancellationToken)
    {
        long? projectId = ProjectId;
        FilterChoices choices = await Filters.GetChoicesAsync(projectId, cancellationToken);
        Remembered.Keep(projectId, choices);
        Choices = choices;
    }

    protected void RecallChoices() => Choices = Remembered.Of(ProjectId);

    /// <summary>Marks the conditions that name what is gone, unless the filter was changed meanwhile.</summary>
    protected async Task MarkUnavailableAsync(CancellationToken cancellationToken)
    {
        if (Filter is not { IsEmpty: false } asked)
            return;

        string? written = _readText;
        FilterGroup? marked = await Filters.MarkUnavailableAsync(asked, ProjectId, cancellationToken);
        if (marked is not null && ReferenceEquals(Filter, asked) && _readText == written)
            Filter = marked;
    }

    /// <summary>Writes <paramref name="filter" /> into the address, null for none, unless it is larger than one can be.</summary>
    protected Task WriteAsync(FilterGroup? filter)
    {
        IsTooLarge = filter is not null && !FilterRules.IsValid(filter);
        if (IsTooLarge)
        {
            Filter = FilterAddress.Read(_readText);
            return Task.CompletedTask;
        }

        string? written = FilterAddress.Write(filter);
        Filter = written is null ? null : filter;
        _readText = written;
        return TextChanged.InvokeAsync(written);
    }
}
