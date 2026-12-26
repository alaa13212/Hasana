using System.Text.Json;
using Hasana.Application.Refusals;
using Hasana.Server.Client.Forms;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>An editor of a template that is saved whole, and that shows what someone else saved meanwhile before it saves over it.</summary>
public abstract class TemplateEditorBase<TTemplate, TForm> : ComponentBase
    where TTemplate : class
    where TForm : class, new()
{
    private TTemplate? _shown;

    private string _filled = string.Empty;
    private bool _isStartingAgain = true;

    /// <summary>The template as it was last read; the answers start again only from the one read after they were saved or dropped.</summary>
    [Parameter, EditorRequired]
    public TTemplate Template { get; set; } = null!;

    /// <summary>Runs once the answers are saved, or dropped for someone else's, to read the template again.</summary>
    [Parameter]
    public EventCallback OnSaved { get; set; }

    /// <summary>Whether an answer differs from the template as it was read.</summary>
    public bool IsChanged => JsonSerializer.Serialize(Form) != _filled;

    /// <summary>The answers.</summary>
    protected TForm Form { get; private set; } = new();

    /// <summary>What someone else saved since the template was read; null for nothing.</summary>
    protected TTemplate? Theirs { get; private set; }

    /// <summary>The form the answers are sent with.</summary>
    protected RefusalForm<TForm> Answers { get; set; } = null!;

    protected bool IsSending { get; set; }

    /// <summary>The refusal that says someone else saved the template since it was read.</summary>
    protected abstract Refusal SavedMeanwhile { get; }

    protected sealed override void OnInitialized() => FillForm();

    protected sealed override void OnParametersSet() => FillForm();

    /// <summary>The answers that keep <paramref name="template" /> as it is.</summary>
    protected abstract TForm FormOf(TTemplate template);

    /// <summary>Saves <paramref name="form" />.</summary>
    protected abstract Task ChangeAsync(TForm form);

    /// <summary>The template as it is saved now.</summary>
    protected abstract Task<TTemplate> ReadAgainAsync();

    /// <summary>Makes the answers a change of <paramref name="theirs" />.</summary>
    protected abstract void ReplaceVersion(TTemplate theirs);

    /// <summary>Saves the answers, or reads what someone else saved since the template was read.</summary>
    protected async Task SaveAsync(TForm form)
    {
        try
        {
            await ChangeAsync(form);
            Theirs = null;
        }
        catch (RefusedException refused) when (refused.Reason == SavedMeanwhile)
        {
            Theirs = await ReadAgainAsync();
        }
    }

    protected Task SavedAsync() => Theirs is null ? StartAgainAsync() : Task.CompletedTask;

    /// <summary>Has the template read again and the answers start from it.</summary>
    protected Task StartAgainAsync()
    {
        _isStartingAgain = true;
        return OnSaved.InvokeAsync();
    }

    /// <summary>Sends the answers again as a change of the version someone else saved.</summary>
    protected Task SaveMineAsync()
    {
        ReplaceVersion(Theirs!);
        Theirs = null;
        return Answers.SubmitAsync();
    }

    /// <summary>Starts the answers from the template when they are to start again.</summary>
    private void FillForm()
    {
        if (ReferenceEquals(_shown, Template))
            return;

        _shown = Template;
        if (!_isStartingAgain)
            return;

        _isStartingAgain = false;
        Theirs = null;
        Form = FormOf(Template);
        _filled = JsonSerializer.Serialize(Form);
    }
}
