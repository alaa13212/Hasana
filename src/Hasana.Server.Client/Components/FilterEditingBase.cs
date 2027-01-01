using Hasana.Application.Filtering;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A control that changes the filter in a page's address.</summary>
public abstract class FilterEditingBase : ActingComponentBase
{
    private string? _readText;
    private FilterChoices? _choices;
    private FilterEditorSetup? _setup;
    private SetupBasis _setupBasis;

    /// <summary>What the control's element ids start with.</summary>
    [Parameter]
    public string Id { get; set; } = FilterBuilder.ID;

    /// <summary>The filter as the page's address writes it; null for none.</summary>
    [Parameter]
    public string? Text { get; set; }

    /// <summary>The project the page shows, whose sections, tags and Custom fields are offered; null for every readable one.</summary>
    [Parameter]
    public long? ProjectId { get; set; }

    /// <summary>What is offered where the page narrows what it has read; null where the server offers it.</summary>
    [Parameter]
    public FilterOffer? Offer { get; set; }

    /// <summary>Runs with the filter to write into the address, null for none.</summary>
    [Parameter]
    public EventCallback<string?> TextChanged { get; set; }

    [Inject]
    protected ITaskFilterService Filters { get; set; } = null!;

    /// <summary>The filter being changed; null for none.</summary>
    protected FilterGroup? Filter { get; private set; }

    /// <summary>What the filter can be made of; null until it was read once.</summary>
    protected FilterChoices? Choices => Offer?.Choices ?? _choices;

    /// <summary>Whether the last change made the filter larger than one can be, and was left out.</summary>
    protected bool IsTooLarge { get; private set; }

    /// <summary>What the filter narrows.</summary>
    protected FilterOf Of => Filter?.Of ?? Offer?.Of ?? FilterOf.Tasks;

    /// <summary>What the editors of the filter offer, the same one until that or the filter changes; null until the choices are read.</summary>
    protected FilterEditorSetup? Setup
    {
        get
        {
            SetupBasis basis = new(Choices, Offer, ProjectId is not null, Of, _readText);
            if (_setup is null || basis != _setupBasis)
                (_setup, _setupBasis) = (SetupOf(basis), basis);

            return _setup;
        }
    }

    /// <summary>The filter as it was last read from the address or written into it; null for none.</summary>
    protected string? Written => _readText;

    [Inject]
    private IFilterChoiceMemory Remembered { get; set; } = null!;

    protected override async Task OnParametersSetAsync()
    {
        await base.OnParametersSetAsync();
        if (_readText == Text)
        {
            if (Filter is { } shown)
                Offer?.Mark(shown);

            return;
        }

        _readText = Text;
        Filter = Read(Text);
        await TakeUpAsync();
    }

    /// <summary>Runs once another filter than the one being changed was in the address.</summary>
    protected virtual Task TakeUpAsync() => Task.CompletedTask;

    /// <summary>Shows the choices known already and reads them anew.</summary>
    protected async Task ReadChoicesAsync(CancellationToken cancellationToken)
    {
        if (Offer is not null)
            return;

        long? projectId = ProjectId;
        FilterChoices choices = await Filters.GetChoicesAsync(projectId, cancellationToken);
        Remembered.Keep(projectId, choices);
        _choices = choices;
    }

    protected void RecallChoices() => _choices = Remembered.Of(ProjectId);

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
            Filter = Read(_readText);
            return Task.CompletedTask;
        }

        string? written = Offer is not null && filter is { IsEmpty: true } ? null : FilterAddress.Write(filter);
        Filter = written is null ? null : filter;
        _readText = written;
        return TextChanged.InvokeAsync(written);
    }

    private FilterEditorSetup? SetupOf(SetupBasis basis) => basis.Choices is not { } choices ? null : new FilterEditorSetup(choices, basis.IsInProject, basis.Of)
    {
        Offered = basis.Offer?.Fields,
        HasMyTeams = basis.Offer is null,
        CountOf = basis.Offer is { } offer ? condition => offer.CountWith(Filter, condition) : null,
    };

    private FilterGroup? Read(string? text) => Offer is { } offer ? offer.Read(text) : FilterAddress.Read(text);

    /// <summary>What <see cref="Setup" /> is made from, with the filter as the address writes it.</summary>
    // ReSharper disable NotAccessedPositionalProperty.Local -- comparing two of them reads these.
    private readonly record struct SetupBasis(FilterChoices? Choices, FilterOffer? Offer, bool IsInProject, FilterOf Of, string? Text);
}
