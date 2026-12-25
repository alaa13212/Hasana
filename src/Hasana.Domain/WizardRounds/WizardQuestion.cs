namespace Hasana.Domain.WizardRounds;

/// <summary>A question of a Wizard round, or a follow-up of one, which has its section.</summary>
public sealed record WizardQuestion(string Id, string Section, string Title, WizardQuestionKind Kind)
{
    /// <summary>The question in full, below its title.</summary>
    public string? Question { get; init; }

    /// <summary>What to know before answering.</summary>
    public string? Context { get; init; }

    /// <summary>The answers offered, to each row when there are rows; none for a number.</summary>
    public IReadOnlyList<WizardOption> Options { get; init; } = [];

    /// <summary>Whether an answer may be typed instead.</summary>
    public bool IsTypingAllowed { get; init; }

    /// <summary>The words that offer to type an answer; null for the usual ones.</summary>
    public string? TypedLabel { get; init; }

    /// <summary>Whether the question offers to be left open.</summary>
    public bool IsSkippable { get; init; }

    /// <summary>The label of the option the asker recommends; rows have their own.</summary>
    public string? Recommended { get; init; }

    /// <summary>The number the asker recommends.</summary>
    public decimal? RecommendedNumber { get; init; }

    /// <summary>The order of a ranking the asker recommends, best first.</summary>
    public IReadOnlyList<string>? RecommendedOrder { get; init; }

    /// <summary>Why the asker recommends it.</summary>
    public string? Because { get; init; }

    /// <summary>The numbers taken; null for a question that asks for no number.</summary>
    public WizardRange? Range { get; init; }

    public IReadOnlyList<WizardLine> Lines { get; init; } = [];

    /// <summary>What the answer depends on.</summary>
    public IReadOnlyList<WizardEvidence> Evidence { get; init; } = [];

    public IReadOnlyList<WizardPopup> Popups { get; init; } = [];

    public IReadOnlyList<WizardLink> Links { get; init; } = [];

    /// <summary>The questions its answer opens.</summary>
    public IReadOnlyList<WizardQuestion> FollowUps { get; init; } = [];

    /// <summary>The options of the question above that open a follow-up; any answer does when there are none.</summary>
    public IReadOnlyList<string> When { get; init; } = [];

    /// <summary>Whether <paramref name="reply" />, given to this question, is an answer it offers, or only a note.</summary>
    public bool Takes(WizardReply reply)
    {
        if (reply.LineId is null ? Kind == WizardQuestionKind.Table && reply.IsAnswered : Lines.All(line => line.Id != reply.LineId))
            return false;

        return reply switch
        {
            { Order: { } order, Choice: null, Typed: null, Number: null, Winners.Count: 0 } => Kind == WizardQuestionKind.Ranking && IsWholeOrder(order),
            { Order: not null } => false,
            { Choice: null, Typed: not null, Number: null, Winners.Count: 0 } => IsTypingAllowed,
            { Typed: null, Number: null } when Kind == WizardQuestionKind.Bracket => WizardBracket.Play(Options, reply.Winners) is { } bracket && bracket.Winner == reply.Choice,
            { Winners.Count: > 0 } => false,
            { Choice: { } choice, Typed: null, Number: null } => Kind != WizardQuestionKind.Ranking && Options.Any(option => option.Label == choice),
            { Choice: null, Typed: null, Number: { } number } => Range?.Takes(number) == true,
            { Choice: null, Typed: null, Number: null } => true,
            _ => false,
        };
    }

    /// <summary>The question without the data of the pictures that its file holds.</summary>
    public WizardQuestion WithoutPictureData() => this with
    {
        Evidence = Evidence.Select(piece => piece.WithoutPictureData()).ToList(),
        Popups = Popups.Select(popup => popup with { Evidence = popup.Evidence.Select(piece => piece.WithoutPictureData()).ToList() }).ToList(),
        FollowUps = FollowUps.Select(followUp => followUp.WithoutPictureData()).ToList(),
    };

    /// <summary>Whether <paramref name="order" /> names every option once.</summary>
    internal bool IsWholeOrder(IReadOnlyCollection<string> order) => order.Count == Options.Count && Options.Select(option => option.Label).ToHashSet().SetEquals(order);
}
