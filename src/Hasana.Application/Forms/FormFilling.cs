using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>A Form being filled in: an answer for each of its questions and headings, checked together.</summary>
public sealed class FormFilling : ICompositeForm
{
    private readonly long _formId;
    private readonly int _version;

    /// <summary>The answers, in the order their questions are asked.</summary>
    public IReadOnlyList<QuestionAnswer> Answers { get; }

    IEnumerable<object> ICompositeForm.Parts => Answers;

    /// <summary>The Form <paramref name="form" /> with nothing answered yet, on <paramref name="today" />.</summary>
    public FormFilling(OpenFormView form, DateOnly today)
    {
        _formId = form.Id;
        _version = form.Version;
        Answers = form.Questions.Select(question => new QuestionAnswer(question, today)).ToList();
    }

    /// <summary>Takes over the answers of <paramref name="earlier" /> to the questions this one still asks for the same kind of answer.</summary>
    public void KeepAnswersOf(FormFilling earlier)
    {
        foreach (QuestionAnswer answer in Answers)
        {
            if (earlier.Answers.FirstOrDefault(other => other.Question.Id == answer.Question.Id) is { } given && given.Question.Kind == answer.Question.Kind)
                answer.Take(given.ToSubmitted());
        }
    }

    /// <summary>Takes the answers sent; every one that is missing or wrong, in the order the questions are asked, one to a question.</summary>
    public IReadOnlyList<AnswerRefusal> Receive(IReadOnlyCollection<SubmittedAnswer> submitted)
    {
        List<AnswerRefusal> refused = submitted.Select(answer => answer.QuestionId).Except(Answers.Select(answer => answer.Question.Id))
            .Select(id => new AnswerRefusal(id, string.Empty, Refusal.UnreadableAnswer)).ToList();
        foreach (QuestionAnswer answer in Answers)
        {
            List<SubmittedAnswer> given = submitted.Where(item => item.QuestionId == answer.Question.Id).ToList();
            bool isReadable = given.Count == 0 || (given.Count == 1 && answer.Take(given[0]));
            Refusal? reason = isReadable ? RefusalRules.Check(answer).Select(rule => (Refusal?)rule.Refusal).FirstOrDefault() : Refusal.UnreadableAnswer;
            if (reason is { } found)
                refused.Add(new AnswerRefusal(answer.Question.Id, answer.Question.Label, found));
        }

        return refused;
    }

    /// <summary>The answers given, to be sent.</summary>
    public FormSubmission ToSubmission() => new()
    {
        FormId = _formId,
        Version = _version,
        Answers = Answers.Where(answer => answer.IsGiven).Select(answer => answer.ToSubmitted()).ToList(),
    };

    /// <summary>The answer that fills <paramref name="place" />; null when no question does.</summary>
    public QuestionAnswer? AnswerFor(FormAnswerPlace place) => Answers.FirstOrDefault(answer => answer.Question.Fills == place);
}
