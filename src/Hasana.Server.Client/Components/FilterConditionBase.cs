using Hasana.Application.Filtering;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>What changes one condition of a filter.</summary>
public abstract class FilterConditionBase : ComponentBase
{
    /// <summary>What the element ids start with.</summary>
    [Parameter, EditorRequired]
    public string Id { get; set; } = string.Empty;

    /// <summary>The condition being changed.</summary>
    [Parameter, EditorRequired]
    public FilterCondition Condition { get; set; } = null!;

    [Parameter, EditorRequired]
    public FilterEditorSetup Setup { get; set; } = null!;

    /// <summary>Runs once the condition was changed.</summary>
    [Parameter]
    public EventCallback OnChanged { get; set; }

    protected Task CompareAsync(FilterOperator filterOperator)
    {
        Condition.Operator = filterOperator;
        if (FilterFields.IsUnary(filterOperator))
            Condition.Values = [];

        return ChangedAsync();
    }

    protected Task ChangedAsync()
    {
        Condition.IsUnavailable = false;
        Condition.GoneOptions = null;
        return OnChanged.InvokeAsync();
    }
}
