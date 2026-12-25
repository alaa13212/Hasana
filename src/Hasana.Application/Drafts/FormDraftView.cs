using Hasana.Application.Forms;
using Hasana.Domain.Drafts;

namespace Hasana.Application.Drafts;

/// <summary>The caller's draft of a Form: which Form it answers, how many times it was saved, and the answers.</summary>
public sealed record FormDraftView(DraftedForm Form, long Version, IReadOnlyList<SubmittedAnswer> Answers) : IKeptDraft
{
    bool IKeptDraft.IsTaskClosedSince => false;

    /// <summary>The draft <paramref name="draft" />, read with its Form and that one's project, holding <paramref name="answers" />.</summary>
    public static FormDraftView From(Draft draft, IReadOnlyList<SubmittedAnswer> answers) => new(DraftedForm.From(draft.Form!), draft.Version, answers);

    /// <summary>This draft holding <paramref name="answers" /> in place of its own.</summary>
    public FormDraftView Holding(IReadOnlyList<SubmittedAnswer> answers) => this with { Answers = answers };
}
