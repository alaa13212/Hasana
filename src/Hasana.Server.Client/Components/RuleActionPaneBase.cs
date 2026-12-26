using Hasana.Application.Rules;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace Hasana.Server.Client.Components;

/// <summary>A pane that changes one action of a Rule.</summary>
public abstract class RuleActionPaneBase : ComponentBase
{
    /// <summary>The action the pane changes.</summary>
    [Parameter, EditorRequired]
    public RuleActionForm Action { get; set; } = null!;

    /// <summary>What the action may name.</summary>
    [Parameter, EditorRequired]
    public RuleChoices Offered { get; set; } = RuleChoices.NONE;

    /// <summary>Closes the pane.</summary>
    [Parameter, EditorRequired]
    public EventCallback OnClose { get; set; }

    /// <summary>Runs once the action is changed.</summary>
    [Parameter]
    public EventCallback OnChanged { get; set; }

    [CascadingParameter]
    private EditContext EditContext { get; set; } = null!;

    /// <summary>Takes away what the step was refused for and tells the page of the change.</summary>
    protected Task TellAsync()
    {
        EditContext.NotifyFieldChanged(new FieldIdentifier(Action, nameof(RuleActionForm.IsComplete)));
        return OnChanged.InvokeAsync();
    }
}
