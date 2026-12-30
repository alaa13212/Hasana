using System.Text.Json.Serialization;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>The texts, questions, target and the way it asks for a name and email of a Form as they are saved, all together.</summary>
public sealed class FormContentForm : ICompositeForm
{
    /// <summary>The key of the question that named the task when <see cref="NameByPattern" /> was called; null for none.</summary>
    private Guid? _namedBefore;

    public long FormId { get; set; }

    /// <summary>The <see cref="FormBuilderView.Saves" /> of the Form these change; 0 for a Form of a project template.</summary>
    public int Saves { get; set; }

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

    /// <summary>Whether tasks are named by <see cref="NameParts" /> instead of by the question that fills the name.</summary>
    public bool IsNamedByPattern { get; set; }

    /// <summary>The parts of the name of a Form named by them, in their order.</summary>
    public List<FormNamePartForm> NameParts { get; set; } = new();

    /// <summary>Where the tasks are sent.</summary>
    public FormTarget Target { get; set; }

    /// <summary>The id of the section the tasks go in when no answer picks one; null for none.</summary>
    public long? SectionId { get; set; }

    /// <summary>Whether the section the tasks went in was removed and none was chosen since.</summary>
    public bool HasLostSection { get; set; }

    /// <summary>How much of the Form people see at once.</summary>
    [DefinedValue(Refusal.InvalidFormQuestions)]
    public FormPace Pace { get; set; }

    /// <summary>How the Form asks someone without an account for their name.</summary>
    [DefinedValue(Refusal.InvalidFormQuestions)]
    public ContactAsk NameAsk { get; set; }

    /// <summary>How the Form asks someone without an account for their email.</summary>
    [DefinedValue(Refusal.InvalidFormQuestions)]
    public ContactAsk EmailAsk { get; set; }

    /// <summary>The question whose answer picks the section; null for none.</summary>
    [JsonIgnore]
    public FormQuestionForm? SectionPicker => Questions.Find(question => question.IsSectionPicker);

    /// <summary>Whether the Form or an answer that picks the section lost the one it named.</summary>
    [JsonIgnore]
    public bool HasAnyLostSection => HasLostSection || Questions.Exists(question => question.IsSectionLost);

    /// <summary>Whether each part of the name is there once, and each answer among them is one a name can hold.</summary>
    [JsonIgnore]
    public bool HasValidNameParts => NameParts.Distinct().Count() == NameParts.Count && NameParts.All(IsPartValid);

    /// <summary>The question that names the task, or would without a pattern: the one that did before, or else the first, among the short texts that fill nothing and always show; null for none.</summary>
    [JsonIgnore]
    public FormQuestionForm? NameQuestion => Questions.Find(question => question.Fills == FormAnswerPlace.Name)
                                             ?? Questions.Find(question => question.Key == _namedBefore && CanTakeName(question))
                                             ?? Questions.Find(CanTakeName);

    IEnumerable<object> ICompositeForm.Parts => Questions;

    /// <summary>The content of a new Form called <paramref name="name" />, which asks in <paramref name="words" /> what is needed, and when.</summary>
    public static FormContentForm ForNew(string name, FormStartingWords words) =>
        new() { Name = name, Questions = [FormQuestionForm.ForName(words.NameQuestion), FormQuestionForm.ForRequestedDate(words.RequestedDateQuestion)] };

    /// <summary>The content of <paramref name="form" />, to be changed.</summary>
    public static FormContentForm From(FormBuilderView form)
    {
        List<FormQuestionForm> questions = FormQuestionForm.ListOf(form.Questions);
        return new FormContentForm
        {
            FormId = form.Id,
            Saves = form.Saves,
            Name = form.Name,
            Introduction = form.Introduction,
            AfterSending = form.AfterSending,
            Questions = questions,
            IsNamedByPattern = form.IsNamedByPattern,
            NameParts = form.NameParts.Select(part => new FormNamePartForm(part.Kind, questions.Find(question => question.Id == part.QuestionId)?.Key)).ToList(),
            Target = form.Target,
            SectionId = form.SectionId,
            HasLostSection = form.HasLostSection,
            Pace = form.Pace,
            NameAsk = form.NameAsk,
            EmailAsk = form.EmailAsk,
        };
    }

    /// <summary>Has tasks named by parts, to start with the Form's name and the answer that named them so far, which is now written into the description.</summary>
    public void NameByPattern()
    {
        IsNamedByPattern = true;
        if (Questions.Find(question => question.Fills == FormAnswerPlace.Name) is not { } named)
            return;

        _namedBefore = named.Key;
        named.Fill(FormAnswerPlace.Unlinked);
        if (NameParts.Count == 0)
            NameParts = [new FormNamePartForm(FormNamePartKind.FormName), new FormNamePartForm(FormNamePartKind.Answer, named.Key)];
    }

    /// <summary>Has <see cref="NameQuestion" /> name tasks, a new first one with <paramref name="words" /> when there is none.</summary>
    public void NameByQuestion(string words)
    {
        IsNamedByPattern = false;
        FormQuestionForm? naming = NameQuestion;
        if (naming is null)
        {
            naming = FormQuestionForm.New(FormQuestionKind.ShortText);
            naming.Label = words;
            Questions.Insert(0, naming);
        }

        naming.Fill(FormAnswerPlace.Name);
        naming.IsRequired = true;
    }

    /// <summary>Puts the tasks in the section with <paramref name="sectionId" /> when no answer picks one, or in none for null.</summary>
    public void PlaceIn(long? sectionId) => (SectionId, HasLostSection) = (sectionId, false);

    /// <summary>Has the answer to <paramref name="question" /> alone pick the section, or no answer for null.</summary>
    public void PickSectionBy(FormQuestionForm? question)
    {
        foreach (FormQuestionForm other in Questions)
            other.IsSectionPicker = other == question;
    }

    /// <summary>
    ///     Takes where <paramref name="saved" /> sends its tasks now, and the sections of its options that were marked as lost, unless they were changed here since
    ///     <paramref name="before" /> was read.
    /// </summary>
    public void FollowDestination(FormBuilderView before, FormBuilderView saved)
    {
        if (Target == before.Target)
            Target = saved.Target;
        if ((SectionId, HasLostSection) == (before.SectionId, before.HasLostSection))
            (SectionId, HasLostSection) = (saved.SectionId, saved.HasLostSection);

        HashSet<long> lostIds = before.Questions.SelectMany(question => question.Options).Where(option => option.HasLostSection).Select(option => option.Id).ToHashSet();
        Dictionary<long, FormOptionView> following = saved.Questions.SelectMany(question => question.Options).Where(option => lostIds.Contains(option.Id)).ToDictionary(option => option.Id);
        foreach (FormQuestionForm question in Questions.Where(question => question.Options.Any(option => option.HasLostSection)))
            question.Options = question.Options.Select(option => option is { HasLostSection: true, Id: { } id } && following.TryGetValue(id, out FormOptionView? now) ? option.PlacedAs(now) : option).ToList();
    }

    /// <summary>
    ///     Lets go of every section named that is not among <paramref name="sections" />, marking what named it, and, when none is left, of the question that picks one unless an answer to it is
    ///     marked.
    /// </summary>
    public void DropLostSections(IReadOnlyList<FilterChoice> sections)
    {
        HashSet<long> ids = sections.Select(section => section.Id).ToHashSet();
        if (SectionId is { } own && !ids.Contains(own))
            (SectionId, HasLostSection) = (null, true);

        foreach (FormQuestionForm question in Questions.Where(question => question.Options.Any(option => option.SectionId is { } id && !ids.Contains(id))))
            question.Options = question.Options.Select(option => option.SectionId is { } id && !ids.Contains(id) ? option.WithoutSection() : option).ToList();

        if (sections.Count == 0 && SectionPicker is not { IsSectionLost: true })
            PickSectionBy(null);
    }

    /// <summary>The parts the name does not have yet: an answer each that a name can hold, the sender and the Form's name.</summary>
    public IReadOnlyList<FormNamePartForm> OfferedNameParts() => Questions.Where(question => question.Kind.CanNameTask())
        .Select(question => new FormNamePartForm(FormNamePartKind.Answer, question.Key))
        .Append(new FormNamePartForm(FormNamePartKind.Sender))
        .Append(new FormNamePartForm(FormNamePartKind.FormName))
        .Except(NameParts)
        .ToList();

    /// <summary>Takes the answers out of the name that the Form no longer asks for, or that a name cannot hold.</summary>
    public void DropLostNameParts() => NameParts.RemoveAll(part => !IsPartValid(part));

    /// <summary>Has every single choice linked to a Dropdown among <paramref name="fields" /> offer the options it has now.</summary>
    public void Follow(IReadOnlyList<CustomFieldSummary> fields)
    {
        foreach (FormQuestionForm question in Questions)
        {
            if (fields.FirstOrDefault(item => item.Id == question.CustomFieldId) is { } field)
                question.Follow(field);
        }
    }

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
        DropLostNameParts();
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

    /// <summary>Whether <paramref name="question" />, which does not name the task, could.</summary>
    private static bool CanTakeName(FormQuestionForm question) => question is { Kind: FormQuestionKind.ShortText, Fills: FormAnswerPlace.Unlinked, IsDependent: false };

    private bool IsPartValid(FormNamePartForm part) => part.Kind switch
    {
        FormNamePartKind.Answer => Questions.Find(item => item.Key == part.Question) is { } question && question.Kind.CanNameTask(),
        FormNamePartKind.Sender or FormNamePartKind.FormName => part.Question is null,
        _ => false,
    };
}
