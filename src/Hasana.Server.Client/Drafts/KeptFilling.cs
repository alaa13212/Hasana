using Hasana.Application.Drafts;
using Hasana.Application.Forms;

namespace Hasana.Server.Client.Drafts;

/// <summary>A Form being filled in, its answers kept as the person's draft.</summary>
internal sealed class KeptFilling : IAsyncDisposable
{
    private readonly DateOnly _today;

    /// <summary>The Form filled in.</summary>
    public OpenFormView Form { get; private set; }

    /// <summary>The answers.</summary>
    public FormFilling Filling { get; private set; }

    /// <summary>Restores and saves the draft.</summary>
    public DraftKeeper<SaveFormDraftForm, FormDraftView> Keeper { get; }

    /// <summary><paramref name="form" /> with nothing answered yet on <paramref name="today" />, kept by <paramref name="keeping" />.</summary>
    public KeptFilling(OpenFormView form, DateOnly today, DraftKeeping keeping)
    {
        _today = today;
        Form = form;
        Filling = new FormFilling(form, today);
        Keeper = new DraftKeeper<SaveFormDraftForm, FormDraftView>(new DraftEditor<SaveFormDraftForm, FormDraftView>(Snapshot, Show, Empty, keeping.Changed), new FormDraftStore(keeping.Drafts, form), keeping.Clock);
    }

    public ValueTask DisposeAsync() => Keeper.DisposeAsync();

    /// <summary>Moves the answers to the questions of <paramref name="latest" />, the Form as it is now; those added since take what <paramref name="draft" /> holds.</summary>
    public void Move(OpenFormView latest, FormDraftView? draft)
    {
        FormFilling moved = new(latest, _today);
        moved.KeepAnswersOf(Filling);
        moved.RestoreAdded(draft?.Answers ?? [], Filling);
        (Form, Filling) = (latest, moved);
    }

    private SaveFormDraftForm Snapshot() => Filling.ToDraft();

    /// <summary>Fills the Form with <paramref name="draft" />, leaving the fields alone when they hold the same already.</summary>
    private void Show(FormDraftView draft)
    {
        if (FormDraftStore.PrintOf(draft.Answers) == FormDraftStore.PrintOf(Filling.ToKept()))
            return;

        FormFilling filling = new(Form, _today);
        filling.Restore(draft.Answers);
        Filling = filling;
    }

    private void Empty() => Filling = new FormFilling(Form, _today);
}
