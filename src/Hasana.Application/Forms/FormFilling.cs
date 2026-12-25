using Hasana.Application.Drafts;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>A Form being filled in: an answer for each of its questions and headings, those that show checked together.</summary>
public sealed class FormFilling : ICompositeForm
{
    private readonly Guid _key;
    private readonly int _version;

    /// <summary>The answers, in the order their questions are asked.</summary>
    public IReadOnlyList<QuestionAnswer> Answers { get; }

    IEnumerable<object> ICompositeForm.Parts => Answers.Where(answer => answer.IsShown);

    /// <summary>The Form <paramref name="form" /> with nothing answered yet but the Requested date of a task it is filled in on, on <paramref name="today" />.</summary>
    public FormFilling(OpenFormView form, DateOnly today)
    {
        _key = form.Key;
        _version = form.Version;
        List<QuestionAnswer> answers = new();
        foreach (FormQuestionView question in form.Questions)
        {
            QuestionAnswer? earlier = answers.Find(answer => answer.Question.Options.Any(option => question.ShownFor.Contains(option.Id)));
            FilledTask? dated = question.Fills == FormAnswerPlace.RequestedDate ? form.Task : null;
            answers.Add(new QuestionAnswer(question, today) { Earlier = earlier, Previous = answers.LastOrDefault(), TaskDate = dated?.RequestedDate, Date = dated?.RequestedDate, IsSettled = dated is { IsDateSettled: true } });
        }

        Answers = answers;
    }

    /// <summary>Takes over the answers of <paramref name="earlier" /> to the questions this one still asks for the same kind of answer.</summary>
    public void KeepAnswersOf(FormFilling earlier)
    {
        foreach (QuestionAnswer answer in Answers)
        {
            if (earlier.Answers.FirstOrDefault(other => other.Question.Id == answer.Question.Id) is { } given && given.Question.Kind == answer.Question.Kind)
                answer.Keep(given);
        }
    }

    /// <summary>Takes the answers <paramref name="kept" /> to the questions this one asks and <paramref name="earlier" /> did not.</summary>
    public void RestoreAdded(IReadOnlyCollection<SubmittedAnswer> kept, FormFilling earlier) =>
        Restore(kept.Where(given => earlier.Answers.All(answer => answer.Question.Id != given.QuestionId)).ToList());

    /// <summary>Takes the answers <paramref name="kept" /> to the questions this one still asks, unchecked and less the options it no longer has.</summary>
    public void Restore(IReadOnlyCollection<SubmittedAnswer> kept)
    {
        foreach (SubmittedAnswer given in kept)
            Answers.FirstOrDefault(answer => answer.Question.Id == given.QuestionId)?.Restore(given);
    }

    /// <summary>Every answer there is, given to questions that show or not, for <see cref="Restore" /> to take later.</summary>
    public List<SubmittedAnswer> ToKept() => Answers.Where(answer => answer.IsFilled).Select(answer => answer.ToSubmitted()).ToList();

    /// <summary>What there is to keep as a draft: the questions asked and every answer there is.</summary>
    public SaveFormDraftForm ToDraft() => new() { Key = _key, QuestionIds = Answers.Select(answer => answer.Question.Id).ToList(), Answers = ToKept() };

    /// <summary>
    ///     Takes the answers sent, less those to questions the others hide; every one that is missing or wrong, or that the task settles, in the order the questions are asked, one to a question.
    /// </summary>
    public IReadOnlyList<AnswerRefusal> Receive(IReadOnlyCollection<SubmittedAnswer> submitted)
    {
        List<AnswerRefusal> refused = submitted.Select(answer => answer.QuestionId).Except(Answers.Select(answer => answer.Question.Id))
            .Select(id => new AnswerRefusal(id, string.Empty, Refusal.UnreadableAnswer)).ToList();
        foreach (QuestionAnswer answer in Answers.Where(answer => answer.IsShown))
        {
            List<SubmittedAnswer> given = submitted.Where(item => item.QuestionId == answer.Question.Id).ToList();
            if (answer.IsSettled)
            {
                if (given.Count > 0)
                    refused.Add(new AnswerRefusal(answer.Question.Id, answer.Question.Label, Refusal.RequestedDateNotAllowed));

                continue;
            }

            bool isReadable = given.Count == 0 || (given.Count == 1 && answer.Take(given[0]));
            Refusal? reason = isReadable ? RefusalRules.Check(answer).Select(rule => (Refusal?)rule.Refusal).FirstOrDefault() : Refusal.UnreadableAnswer;
            if (reason is { } found)
                refused.Add(new AnswerRefusal(answer.Question.Id, answer.Question.Label, found));
        }

        return refused;
    }

    /// <summary>Takes the answers sent, as <see cref="Receive" /> does; refuses with an <see cref="AnswersRefusedException" /> when any is missing or wrong.</summary>
    public void Accept(IReadOnlyCollection<SubmittedAnswer> submitted)
    {
        if (Receive(submitted) is { Count: > 0 } refused)
            throw new AnswersRefusedException(refused);
    }

    /// <summary>The answers given to the questions that show, less the date the task has already, to be sent.</summary>
    public FormSubmission ToSubmission() => new()
    {
        Key = _key,
        Version = _version,
        Answers = Answers.Where(answer => answer.IsGiven && (answer.TaskDate is null || !answer.IsTaskDate)).Select(answer => answer.ToSubmitted()).ToList(),
    };

    /// <summary>The answer that fills <paramref name="place" />; null when no question that shows does.</summary>
    public QuestionAnswer? AnswerFor(FormAnswerPlace place) => Answers.FirstOrDefault(answer => answer.Question.Fills == place && answer.IsShown);
}
