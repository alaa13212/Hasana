using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>The texts and questions of a Form as they are saved, all together.</summary>
public sealed class FormContentForm : ICompositeForm
{
    public long FormId { get; set; }

    [ValidDisplayName(Refusal.MissingFormName)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The Rich text above the questions; empty for none.</summary>
    public string Introduction { get; set; } = string.Empty;

    /// <summary>The plain text shown after sending; empty for none.</summary>
    [MaxTextLength(Refusal.AfterSendingTooLong, Form.MAX_AFTER_SENDING_LENGTH)]
    public string AfterSending { get; set; } = string.Empty;

    /// <summary>The questions and headings, in the order they are asked.</summary>
    [MaxCount(Refusal.TooManyFormQuestions, Form.MAX_QUESTIONS)]
    public List<FormQuestionForm> Questions { get; set; } = new();

    IEnumerable<object> ICompositeForm.Parts => Questions;

    /// <summary>The content of <paramref name="form" />, to be changed.</summary>
    public static FormContentForm From(FormBuilderView form) => new()
    {
        FormId = form.Id,
        Name = form.Name,
        Introduction = form.Introduction,
        AfterSending = form.AfterSending,
        Questions = FormQuestionForm.ListOf(form.Questions),
    };

    /// <summary>The question whose answer <paramref name="question" /> shows for; null when it always shows.</summary>
    public FormQuestionForm? EarlierOf(FormQuestionForm question) => question.DependsOn is { } key ? Questions.Find(other => other.Key == key) : null;

    /// <summary>The questions and headings that show only for some answers to <paramref name="question" />.</summary>
    public IReadOnlyList<FormQuestionForm> DependentsOf(FormQuestionForm question) => Questions.Where(other => other.DependsOn == question.Key).ToList();

    /// <summary>How many questions stand above <paramref name="question" /> in the chain it depends on; 0 when it always shows.</summary>
    public int DepthOf(FormQuestionForm question) => EarlierOf(question) is { } earlier ? DepthOf(earlier) + 1 : 0;

    /// <summary>The questions <paramref name="question" /> may depend on: the choice and yes or no questions asked before it.</summary>
    public IReadOnlyList<FormQuestionForm> OffersFor(FormQuestionForm question) => Questions.TakeWhile(other => other != question).Where(other => other.Kind.HasOptions()).ToList();

    /// <summary>Whether <paramref name="question" /> can move by <paramref name="places" />: within the list, and leaving every question below the one it depends on.</summary>
    public bool CanMove(FormQuestionForm question, int places)
    {
        int to = Questions.IndexOf(question) + places;
        return to >= 0 && to < Questions.Count && !IsBlockedByDependence(question, places);
    }

    /// <summary>Whether moving <paramref name="question" /> by <paramref name="places" /> would put a question above the one it depends on.</summary>
    public bool IsBlockedByDependence(FormQuestionForm question, int places)
    {
        int from = Questions.IndexOf(question);
        return places < 0
            ? EarlierOf(question) is { } earlier && Questions.IndexOf(earlier) >= from + places
            : DependentsOf(question).Any(dependent => Questions.IndexOf(dependent) <= from + places);
    }

    /// <summary>Moves <paramref name="question" /> by <paramref name="places" />; false, moving nothing, when it cannot.</summary>
    public bool Move(FormQuestionForm question, int places)
    {
        if (places == 0 || !CanMove(question, places))
            return false;

        int from = Questions.IndexOf(question);
        Questions.RemoveAt(from);
        Questions.Insert(from + places, question);
        return true;
    }

    /// <summary>Takes <paramref name="question" /> out; those that depended on it always show.</summary>
    public void Remove(FormQuestionForm question)
    {
        Questions.Remove(question);
        DropLostConditions();
    }

    /// <summary>Lets go of every option a question depends on that the Form no longer has; a question left with none always shows.</summary>
    public LostConditions DropLostConditions()
    {
        List<FormQuestionForm> narrowed = new();
        List<FormQuestionForm> alwaysShown = new();
        foreach (FormQuestionForm question in Questions.Where(question => question.IsDependent))
        {
            HashSet<Guid> offered = EarlierOf(question)?.Options.Select(option => option.Key).ToHashSet() ?? [];
            List<Guid> kept = question.ShownFor.Where(offered.Contains).ToList();
            if (kept.Count == question.ShownFor.Count && offered.Count > 0)
                continue;

            question.ShownFor = kept;
            if (kept.Count > 0)
            {
                narrowed.Add(question);
                continue;
            }

            question.DependsOn = null;
            alwaysShown.Add(question);
        }

        return new LostConditions(narrowed, alwaysShown);
    }
}
