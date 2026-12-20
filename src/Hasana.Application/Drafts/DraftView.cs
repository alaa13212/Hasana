using Hasana.Domain.Drafts;

namespace Hasana.Application.Drafts;

/// <summary>One of the caller's drafts as the screen that restores it shows it.</summary>
/// <param name="IsDescriptionChanged">Whether the task's description is no longer the one the draft started from.</param>
/// <param name="IsTaskClosedSince">Whether the task closed after the draft was started.</param>
public sealed record DraftView(
    DraftKind Kind,
    string Text,
    long Version,
    bool IsDescriptionChanged,
    bool IsTaskClosedSince,
    IReadOnlyList<DraftFileView> Files,
    IReadOnlyList<DraftLinkView> Links)
{
    /// <summary>The draft as it compares with its task now, as <paramref name="readout" /> read it.</summary>
    public static DraftView From(Draft draft, DraftReadout readout) => new(
        draft.Kind,
        readout.Text,
        draft.Version,
        draft.Kind == DraftKind.Description && draft.BasedOn != readout.Task.Description,
        readout.Task.IsClosed && !draft.IsTaskClosedAtStart,
        draft.Attachments.OrderBy(file => file.Id).Select(DraftFileView.From).ToList(),
        draft.Links.Select(DraftLinkView.From).ToList());

    /// <summary>This draft holding <paramref name="text" /> in place of its own.</summary>
    public DraftView Holding(string text) => this with { Text = text };
}
