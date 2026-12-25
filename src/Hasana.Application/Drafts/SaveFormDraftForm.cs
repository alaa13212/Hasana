using Hasana.Application.Forms;

namespace Hasana.Application.Drafts;

/// <summary>What saving the draft of a Form asks: the key of the Form's link, the questions the screen asks, the answers given so far, and the version the screen last saw.</summary>
public sealed class SaveFormDraftForm
{
    public Guid Key { get; set; }

    /// <summary>The version of the draft the screen last saw; 0 when it saw none. A screen that saw a draft is refused once it is discarded or sent.</summary>
    public long BaseVersion { get; set; }

    /// <summary>The ids of the questions the screen asks. The draft keeps its answers to any other question the Form has.</summary>
    public List<long> QuestionIds { get; set; } = new();

    /// <summary>The answers, unchecked; a question left unanswered has none.</summary>
    public List<SubmittedAnswer> Answers { get; set; } = new();
}
