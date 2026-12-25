using Hasana.Domain.Attachments;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.WizardRounds;

/// <summary>What one person has answered so far of a Wizard round, seen by them alone but for how many questions it answers.</summary>
[Index(nameof(RoundId), nameof(PersonId), IsUnique = true)]
[Index(nameof(TaskId))]
[Index(nameof(PersonId))]
public sealed class WizardAnswerSet : ITaskScoped
{
    public long Id { get; set; }

    public long TaskId { get; set; }

    /// <summary>The id of the attachment that is the round.</summary>
    public long RoundId { get; set; }

    public long PersonId { get; set; }

    /// <summary>How many questions of the round are answered whole.</summary>
    public int Answered { get; set; }

    /// <summary>How many times an answer was saved or cleared.</summary>
    public int Revision { get; set; }

    /// <summary>The <see cref="Revision" /> the person's answers file holds; null before they finish.</summary>
    public int? FinishedRevision { get; set; }

    public List<WizardAnswer> Answers { get; set; } = [];

    public TaskItem Task { get; set; } = null!;

    public Attachment Round { get; set; } = null!;

    public Person Person { get; set; } = null!;

    /// <summary>Whether answers changed after the person finished.</summary>
    public bool IsChangedSince => FinishedRevision is { } finished && finished != Revision;

    /// <summary>A set with no answers yet, on the task with <paramref name="taskId" />.</summary>
    public static WizardAnswerSet Begin(long taskId, WizardAnswerer answerer) => new() { TaskId = taskId, RoundId = answerer.RoundId, PersonId = answerer.PersonId };

    public WizardReplies ToReplies() => new(Answers.Select(answer => answer.ToReply()));

    /// <summary>
    ///     Whether the person's Agent may say <paramref name="reply" />: they said nothing there themselves, not even a note, and an answer the Agent gave
    ///     changes only until the set is first finished.
    /// </summary>
    public bool TakesFromAgent(WizardReply reply) =>
        FindAnswer(reply) is not { } standing || standing.ToReply().SaysSameAs(reply) || (standing.IsByAgent && FinishedRevision is null);

    /// <summary>Whether <paramref name="reply" />, from the person's Agent, would close a follow-up of <paramref name="round" /> that is open and that the person answered or put a note on themselves.</summary>
    public bool WouldCloseOwnAnswer(WizardReply reply, WizardRound round)
    {
        WizardReplies replies = ToReplies();
        List<string> ownIds = replies.NeededIn(round).Where(said => !said.IsByAgent).Select(said => said.QuestionId).ToList();
        replies.Set(reply);
        return ownIds.Except(replies.NeededIn(round).Select(said => said.QuestionId)).Any();
    }

    /// <summary>Puts <paramref name="reply" />, to a question of <paramref name="round" />, in place of what was said to it before; an empty one clears that, and one that says the same changes nothing.</summary>
    public void Take(WizardReply reply, WizardRound round)
    {
        WizardAnswer? standing = FindAnswer(reply);
        if (standing is null ? reply.IsEmpty : standing.ToReply().SaysSameAs(reply))
            return;

        if (standing is null)
            Answers.Add(WizardAnswer.Of(reply));
        else if (reply.IsEmpty)
            Answers.Remove(standing);
        else
            standing.Take(reply);

        Revision++;
        Answered = ToReplies().CountIn(round);
    }

    /// <summary>Puts the answers <paramref name="file" /> holds in place of all of these, finished.</summary>
    public void BringBack(WizardAnswersFile file)
    {
        Dictionary<(string, string), WizardAnswer> standing = Answers.ToDictionary(answer => (answer.QuestionId, answer.LineId));
        Answers.Clear();
        foreach (WizardReply reply in file.ReadReplies())
        {
            WizardAnswer answer = standing.GetValueOrDefault((reply.QuestionId, reply.LineId ?? string.Empty)) ?? WizardAnswer.Of(reply);
            answer.Take(reply);
            Answers.Add(answer);
        }

        Answered = file.Answered;
        FinishedRevision = ++Revision;
    }

    /// <summary>What is said where <paramref name="reply" /> goes; null for nothing.</summary>
    private WizardAnswer? FindAnswer(WizardReply reply) =>
        Answers.SingleOrDefault(answer => answer.QuestionId == reply.QuestionId && answer.LineId == (reply.LineId ?? string.Empty));
}
