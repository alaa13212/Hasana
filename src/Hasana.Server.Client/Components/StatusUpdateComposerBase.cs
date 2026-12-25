using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A page that posts a new Status update of a project or a goal, or edits one.</summary>
/// <typeparam name="TValue">The statuses to pick from.</typeparam>
public abstract class StatusUpdateComposerBase<TValue> : ActingComponentBase where TValue : struct, Enum
{
    private bool _isFilled;
    private bool _isOvertaken;

    /// <summary>The id of the update edited; null to post a new one.</summary>
    [Parameter]
    public long? StatusUpdateId { get; set; }

    protected bool IsEditing => StatusUpdateId is not null;

    /// <summary>What the person writes.</summary>
    protected StatusUpdateContentBase<TValue> Form { get; private set; } = null!;

    /// <summary>Why the person may not post or edit here; null when they may.</summary>
    protected Refusal? NotAllowed { get; set; }

    /// <summary>Starts over on <paramref name="form" />.</summary>
    protected void Begin(StatusUpdateContentBase<TValue> form)
    {
        Form = form;
        NotAllowed = null;
        _isFilled = false;
        _isOvertaken = false;
    }

    /// <summary>Fills the form with what <paramref name="update" /> says when it was not filled yet, and notes that the person saw it.</summary>
    protected void Fill(IStatusUpdateView<TValue> update)
    {
        StatusUpdateEditFormBase<TValue> form = (StatusUpdateEditFormBase<TValue>)Form;
        if (_isOvertaken || !_isFilled)
            form.Previous = StatusUpdateContent<TValue>.Of(update);

        _isOvertaken = false;
        if (_isFilled)
            return;

        _isFilled = true;
        (form.Value, form.Title, form.CurrentProgress, form.NextSteps) = (update.Summary.Value, update.Summary.Title, update.CurrentProgress, update.NextSteps);
    }

    /// <summary>Once told that someone else changed the update, saving again replaces what they saved.</summary>
    protected Task ReadOvertakenAsync(Refusal refusal)
    {
        if (refusal != Application.Refusals.Refusal.StatusUpdateChanged)
            return Task.CompletedTask;

        _isOvertaken = true;
        return ReloadAsync();
    }
}
