using System.Linq.Expressions;
using Hasana.Application.Refusals;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace Hasana.Server.Client.Forms;

/// <summary>A form field whose answer is a list of items, each added and taken off by itself.</summary>
public abstract class ListFieldBase<TItem> : ComponentBase
{
    /// <summary>The element id of what adds items, which the ids of the list and the refusal start with.</summary>
    [Parameter, EditorRequired]
    public string Id { get; set; } = string.Empty;

    /// <summary>The items in the list.</summary>
    [Parameter]
    public IReadOnlyList<TItem> Value { get; set; } = [];

    [Parameter]
    public EventCallback<IReadOnlyList<TItem>> ValueChanged { get; set; }

    /// <summary>The form property the items go to.</summary>
    [Parameter]
    public Expression<Func<IReadOnlyList<TItem>>> ValueExpression { get; set; } = null!;

    /// <summary>The form property the items go to, as the form knows it.</summary>
    protected FieldIdentifier Field => FieldIdentifier.Create(ValueExpression);

    /// <summary>What the item last given was not added for; null when it was.</summary>
    protected Refusal? AddingRefusal { get; private set; }

    [CascadingParameter]
    private EditContext EditContext { get; set; } = null!;

    /// <summary>Adds <paramref name="item" /> unless it is in the list or <paramref name="refusal" /> speaks against it.</summary>
    protected Task AddAsync(TItem item, Refusal? refusal)
    {
        AddingRefusal = refusal;
        return refusal is not null || Value.Contains(item) ? Task.CompletedTask : ToggleAsync(item);
    }

    /// <summary>Adds <paramref name="item" />, or takes it off when it is in the list.</summary>
    protected async Task ToggleAsync(TItem item)
    {
        AddingRefusal = null;
        await ValueChanged.InvokeAsync(Value.Contains(item) ? Value.Where(kept => !Equals(kept, item)).ToList() : [.. Value, item]);
        EditContext.NotifyFieldChanged(Field);
    }
}
