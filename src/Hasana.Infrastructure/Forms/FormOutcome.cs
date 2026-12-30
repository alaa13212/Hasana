using Hasana.Application.Forms;
using Hasana.Domain.Forms;
using Hasana.Domain.Localisation;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Forms;

/// <summary>
///     What the answers sent through a Form come to on its task: its name, who sent them from outside, the answer that opens the description, the answers written under their questions, the values of
///     Custom fields by their ids, the ids of the Tags, and the id of the section.
/// </summary>
internal sealed class FormOutcome
{
    private const string NAME_SEPARATOR = " - ";

    private readonly List<QuestionAnswer> _written = new();
    private readonly Dictionary<long, FieldAnswer> _fields = new();
    private readonly HashSet<long> _tagIds = new();

    /// <summary>The name for a task it makes; the Form's own for a task there is, which keeps its name.</summary>
    public string Name { get; }

    public long? SectionId { get; }

    /// <summary>The language the Form's name reads in.</summary>
    public Language Language { get; }

    /// <summary>What someone without an account gave as their name and email; null for someone signed in.</summary>
    public SenderContact? Contact { get; }

    public QuestionAnswer? Opening { get; private set; }

    public IReadOnlyList<QuestionAnswer> Written => _written;

    public IReadOnlyDictionary<long, FieldAnswer> Fields => _fields;

    public IReadOnlySet<long> TagIds => _tagIds;

    /// <summary>What <paramref name="sending" /> comes to; of several answers to one place the first fills it, and the others are written under their questions.</summary>
    public FormOutcome(FormSending sending)
    {
        Dictionary<long, FormQuestion> questions = sending.Form.Questions.ToDictionary(question => question.Id);
        Name = NameOf(sending).CutTo(TaskItem.MAX_NAME_LENGTH);
        SectionId = sending.Form.SectionId;
        Contact = sending.Contact;
        Language = FormFillingExtensions.LanguageOf(sending.Form.Name);
        foreach (QuestionAnswer answer in sending.Filling.Answers.Where(answer => answer.IsGiven))
        {
            FormQuestion question = questions[answer.Question.Id];
            GivenAnswer given = new(answer, question, question.Options.Where(option => answer.Picked.Contains(option.Id)).ToList());
            _tagIds.UnionWith(given.Picked.Select(option => option.TagId).OfType<long>().Where(sending.ListedTagIds.Contains));
            if (question.IsSectionPicker && given.Picked is [{ SectionId: { } picked }])
                SectionId = picked;

            if (!Place(given) || (question.Fills == FormAnswerPlace.CustomField && sending.Form.Project.Visibility == ItemVisibility.Private))
                _written.Add(answer);
        }
    }

    /// <summary>Puts <paramref name="given" /> where its question says; false when it fills nothing, or its place is off the project's list or filled already.</summary>
    private bool Place(GivenAnswer given)
    {
        switch (given.Question.Fills)
        {
            case FormAnswerPlace.Description when Opening is null:
                Opening = given.Answer;
                return true;
            case FormAnswerPlace.CustomField when given.Question.CustomField is { IsOffList: false } field:
                return _fields.TryAdd(field.Id, given.ToFieldAnswer());
            default:
                return given.Question.Fills is FormAnswerPlace.Name or FormAnswerPlace.RequestedDate or FormAnswerPlace.Attachments;
        }
    }

    /// <summary>The name of the task: the answer that names it, or the parts of the name less the empty ones, or else the Form's name.</summary>
    private static string NameOf(FormSending sending)
    {
        if (!sending.Form.IsNamedByPattern)
            return sending.Filling.AnswerFor(FormAnswerPlace.Name)?.ToLine() ?? sending.Form.Name;

        string name = string.Join(NAME_SEPARATOR, sending.Form.NameParts.OrderBy(part => part.Position).Select(part => WordsOf(part, sending)).Where(words => words.Length > 0));
        return name.Length > 0 ? name : sending.Form.Name;
    }

    private static string WordsOf(FormNamePart part, FormSending sending) => part.Kind switch
    {
        FormNamePartKind.Answer => sending.Filling.Answers.FirstOrDefault(answer => answer.Question.Id == part.QuestionId && answer.IsGiven)?.ToLine() ?? string.Empty,
        FormNamePartKind.Sender => sending.Sender,
        FormNamePartKind.FormName => sending.Form.Name,
        _ => throw new ArgumentOutOfRangeException(nameof(part), part.Kind, null),
    };

    /// <summary>An answer given to a question, with the options picked.</summary>
    private readonly record struct GivenAnswer(QuestionAnswer Answer, FormQuestion Question, IReadOnlyList<FormOption> Picked)
    {
        /// <summary>The value the answer gives a Custom field of the kind its question fills.</summary>
        public FieldAnswer ToFieldAnswer() =>
            new(Question.Kind == FormQuestionKind.ShortText ? Answer.ToLine() : null, Answer.Number, Picked.Count == 0 ? null : Picked[0].FieldOptionId)
            {
                Date = Answer.Date,
                Seconds = Answer.Seconds,
            };
    }
}
