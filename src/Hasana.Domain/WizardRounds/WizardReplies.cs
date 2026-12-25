namespace Hasana.Domain.WizardRounds;

/// <summary>One person's set of answers to a Wizard round.</summary>
public sealed class WizardReplies(IEnumerable<WizardReply> replies)
{
    private readonly Dictionary<(string QuestionId, string? LineId), WizardReply> _replies = replies.ToDictionary(reply => (reply.QuestionId, reply.LineId));

    public IReadOnlyCollection<WizardReply> All => _replies.Values;

    /// <summary>Puts <paramref name="reply" /> in place of what was said to the same question or row.</summary>
    public void Set(WizardReply reply) => _replies[(reply.QuestionId, reply.LineId)] = reply;

    /// <summary>What was said to the question or follow-up with <paramref name="questionId" />, or to its row with <paramref name="lineId" />; an empty reply for nothing.</summary>
    public WizardReply Of(string questionId, string? lineId = null) => _replies.GetValueOrDefault((questionId, lineId)) ?? new WizardReply(questionId, lineId);

    /// <summary>The follow-ups of <paramref name="question" /> that its answer opens.</summary>
    public IEnumerable<WizardQuestion> OpenedBy(WizardQuestion question)
    {
        WizardReply reply = Of(question.Id);
        return question.FollowUps.Where(followUp => reply.IsAnswered && (followUp.When.Count == 0 || followUp.When.Contains(reply.Choice)));
    }

    /// <summary>What was said to <paramref name="round" />, apart from its follow-ups that the answers above do not open.</summary>
    public IReadOnlyList<WizardReply> NeededIn(WizardRound round)
    {
        HashSet<string> needed = round.Questions.SelectMany(question => OpenedBy(question).Prepend(question)).Select(question => question.Id).ToHashSet();
        return All.Where(reply => needed.Contains(reply.QuestionId)).ToList();
    }

    /// <summary>Whether <paramref name="question" /> is answered whole: each of its rows, and each follow-up its answer opens.</summary>
    public bool IsAnswered(WizardQuestion question) => question.Kind == WizardQuestionKind.Table
        ? question.Lines.All(line => Of(question.Id, line.Id).IsAnswered)
        : Of(question.Id).IsAnswered && OpenedBy(question).All(IsAnswered);

    /// <summary>How many questions of <paramref name="round" /> are answered whole; follow-ups and rows are not counted by themselves.</summary>
    public int CountIn(WizardRound round) => round.Questions.Count(IsAnswered);
}
