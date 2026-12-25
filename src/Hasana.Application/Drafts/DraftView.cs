using Hasana.Domain.Drafts;

namespace Hasana.Application.Drafts;

/// <summary>One of the caller's drafts as the screen that restores it shows it.</summary>
/// <param name="IsTaskClosedSince">Whether the task closed after the draft was started.</param>
public sealed record DraftView(
    string Text,
    long Version,
    bool IsTaskClosedSince,
    IReadOnlyList<DraftFileView> Files,
    IReadOnlyList<DraftLinkView> Links) : IKeptDraft
{
    /// <summary>What a Status update holds beside its text; null for a draft of anything else.</summary>
    public DraftUpdateView? Update { get; init; }

    /// <summary>The text as sanitized HTML, for a reader who may not go on with it.</summary>
    public string Html { get; init; } = string.Empty;

    /// <summary>The next steps of a Status update, as <see cref="Html" /> has the text; empty for a draft of anything else.</summary>
    public string NextStepsHtml { get; init; } = string.Empty;

    /// <summary>The draft as <paramref name="readout" /> read it.</summary>
    public static DraftView From(Draft draft, DraftReadout readout) => new(
        readout.Text,
        draft.Version,
        readout.IsTaskClosed && !draft.IsTaskClosedAtStart,
        draft.Attachments.OrderBy(file => file.Id).Select(DraftFileView.From).ToList(),
        draft.Links.Select(DraftLinkView.From).ToList())
    {
        Update = DraftUpdateView.From(draft, readout),
        Html = readout.Html,
        NextStepsHtml = readout.NextStepsHtml,
    };

    /// <summary>This draft holding the texts of <paramref name="form" /> in place of its own.</summary>
    public DraftView Holding(SaveDraftForm form) => this with { Text = form.Text, Update = Update?.Holding(form.Update) };
}
