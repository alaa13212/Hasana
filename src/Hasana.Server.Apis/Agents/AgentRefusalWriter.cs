using System.Globalization;
using Hasana.Application.Agents;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.WizardRounds;
using Hasana.Domain.Attachments;
using Hasana.Domain.WizardRounds;

namespace Hasana.Server.Apis.Agents;

/// <summary>
///     Writes a refusal for an agent: its reason with the sentence the app shows, one of several tasks with each task in the way, one of a Form's answers with each question in the
///     way, one of a Wizard round with each mistake, one of more readers with what to ask the person instead, one of too many files with what counts for an agent, and one for want of a Form with the id of each Form of the team and a link to it.
/// </summary>
internal sealed class AgentRefusalWriter(IRefusalTexts texts, IHasanaAddress hasana)
{
    private const string ASK_ABOUT_READERS =
        "Nothing was changed. Warning: this lists a private task where more people can read it or its subtasks. Ask your person, and call again with hasConfirmedReaders true only if they agree.";

    private static readonly string FEWER_FILES = string.Create(CultureInfo.InvariantCulture,
        $"Nothing was changed. The files your person's agents are uploading now, those of this call included, may be at most {Attachment.MAX_UNSENT}, together at most {Attachment.MAX_UNSENT_SIZE_LIMITS} times the size limit for one file. Send fewer at once.");

    /// <summary>The code of <paramref name="refused" />, its sentence and what else the agent needs to know.</summary>
    public string TextOf(RefusedException refused) => $"Refused: {Explained(refused.Reason)} {DetailsOf(refused)}".TrimEnd();

    /// <summary>The code of <paramref name="reason" />, then its sentence.</summary>
    private string Explained<TReason>(TReason reason) where TReason : struct, Enum =>
        $"{reason}. {reason switch
        {
            Refusal.MoreReadersNotConfirmed => ASK_ABOUT_READERS,
            Refusal.TooManyUnsentFiles => FEWER_FILES,
            _ => texts.EnglishOf(reason),
        }}";

    private string DetailsOf(RefusedException refused) => refused switch
    {
        FormRequiredException required => $"Nothing was changed. The team takes tasks from an agent only through its forms, which you can read with get_form and send with send_form, or your person can fill in:\n{string.Join('\n', required.Forms.Select(form => $"{form.Id} \"{form.Name}\": {hasana.Root}{FormLink.PathOf(form.LinkKey)}"))}",
        SelectionRefusedException selection => $"Nothing was changed. Each task in the way, with its reason:\n{string.Join('\n', selection.Tasks.Select(LineOf))}",
        AnswersRefusedException answers => $"Nothing was sent. Each question in the way, with its reason:\n{string.Join('\n', answers.Answers.Select(LineOf))}",
        WizardRoundRefusedException round => $"Nothing was added. Each mistake:\n{string.Join('\n', round.Mistakes.Select(LineOf))}",
        _ => refused.Details,
    };

    /// <summary>The id of the question, its words when the Form has it, and the reason.</summary>
    private string LineOf(AnswerRefusal answer) => $"{answer.QuestionId}{(answer.Question.Length == 0 ? string.Empty : $" \"{answer.Question}\"")}: {Explained(answer.Reason)}";

    /// <summary>The number of the question, when the mistake is in one, and the mistake.</summary>
    private string LineOf(WizardProblem mistake) => $"{(mistake.QuestionNumber is { } number ? string.Create(CultureInfo.InvariantCulture, $"question {number}: ") : string.Empty)}{Explained(mistake.Kind)}";

    /// <summary>The id of the task, its name when the agent's person may read it, and the reason.</summary>
    private string LineOf(BlockingTask task) => $"{task.TaskId}{(task.Name is null ? string.Empty : $" \"{task.Name}\"")}: {Explained(task.Reason)}";
}
