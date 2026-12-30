using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Positions;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Forms;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Reads and writes the questions of Forms with their options and conditions, and the names Forms give.</summary>
internal static class FormWritingExtensions
{
    /// <summary><paramref name="forms" />, each with the parts of its name and its questions, their options, their conditions and the Custom fields they fill.</summary>
    public static IQueryable<Form> WithQuestions(this IQueryable<Form> forms) => forms
        .Include(form => form.Questions).ThenInclude(question => question.Options)
        .Include(form => form.Questions).ThenInclude(question => question.Conditions)
        .Include(form => form.Questions).ThenInclude(question => question.CustomField)
        .Include(form => form.NameParts)
        .AsSplitQuery();

    /// <summary>The Form of <paramref name="forms" /> with <paramref name="formId" />, its project and its questions, not tracked; refuses unless it takes answers.</summary>
    public static async Task<Form> FindOpenAsync(this IQueryable<Form> forms, long formId, CancellationToken cancellationToken) =>
        RequireOpen(await forms.ForAnswers().SingleOrDefaultAsync(form => form.Id == formId, cancellationToken) ?? throw new RefusedException(await forms.WhyNoneAsync(formId, cancellationToken)));

    /// <summary>Those of <paramref name="forms" /> that the team with <paramref name="teamId" /> offers and that take answers.</summary>
    public static IQueryable<Form> OfferedBy(this IQueryable<Form> forms, long teamId) => forms.Where(Form.IS_OFFERED_AND_OPEN).Where(form => form.Project.TeamId == teamId);

    /// <summary>Those of <paramref name="forms" /> that teams offer and that take answers, by team and name; only those of the team with <paramref name="teamId" /> when it is given.</summary>
    public static async Task<IReadOnlyList<OfferedForm>> ListOfferedAsync(this IQueryable<Form> forms, long? teamId, CancellationToken cancellationToken)
    {
        IQueryable<Form> offered = teamId is { } id ? forms.OfferedBy(id) : forms.Where(Form.IS_OFFERED_AND_OPEN);
        return await offered.OrderBy(form => form.Project.Team.Name).ThenBy(form => form.Project.TeamId).ThenBy(form => form.Name).ThenBy(form => form.Id)
            .Select(OfferedForm.FROM_FORM).ToListAsync(cancellationToken);
    }

    /// <summary>The Form of <paramref name="forms" /> whose link has <paramref name="key" />, as <see cref="FindOpenAsync(IQueryable{Form}, long, CancellationToken)" /> reads it.</summary>
    public static async Task<Form> FindOpenAsync(this IQueryable<Form> forms, Guid key, CancellationToken cancellationToken) =>
        RequireOpen(await forms.ForAnswers().SingleOrDefaultAsync(form => form.LinkKey == key, cancellationToken) ?? throw new RefusedException(await forms.WhyNoneAsync(key, cancellationToken)));

    /// <summary>What a link with <paramref name="key" /> that none of <paramref name="forms" /> has is refused with: <see cref="Refusal.FormClosed" /> for that of a Form deleted itself or with its project.</summary>
    public static async Task<Refusal> WhyNoneAsync(this IQueryable<Form> forms, Guid key, CancellationToken cancellationToken) =>
        await forms.IgnoreQueryFilters().AnyAsync(form => form.LinkKey == key, cancellationToken) ? Refusal.FormClosed : Refusal.UnknownForm;

    /// <summary>What asking for the Form with <paramref name="formId" /> that <paramref name="forms" /> do not have is refused with, as for a link.</summary>
    public static async Task<Refusal> WhyNoneAsync(this IQueryable<Form> forms, long formId, CancellationToken cancellationToken) =>
        await forms.IgnoreQueryFilters().AnyAsync(form => form.Id == formId, cancellationToken) ? Refusal.FormClosed : Refusal.UnknownForm;

    /// <summary>The Public form whose link has <paramref name="key" />, read as an open one; refuses as <see cref="IPublicFormService" /> says.</summary>
    public static async Task<Form> FindPublicFormAsync(this HasanaDbContext db, Guid key, CancellationToken cancellationToken)
    {
        if (await db.Forms.ForAnswers().SingleOrDefaultAsync(form => form.LinkKey == key, cancellationToken) is not { IsTakingAnswers: true } found)
            throw new RefusedException(Refusal.FormClosed);

        return found.Audience == FormAudience.Anyone && await db.CanOpenFormsToAnyoneAsync(cancellationToken) ? found : throw new RefusedException(Refusal.FormNeedsSignIn);
    }

    /// <summary>Whether the organisation lets Forms be opened to anyone.</summary>
    public static Task<bool> CanOpenFormsToAnyoneAsync(this HasanaDbContext db, CancellationToken cancellationToken) =>
        db.Organisations.Select(organisation => organisation.CanOpenFormsToAnyone).SingleAsync(cancellationToken);

    /// <summary>Gives <paramref name="form" />, read as <see cref="WithQuestions" /> does, the plain texts, questions and section of <paramref name="content" />.</summary>
    public static IReadOnlyList<WrittenQuestion> Write(this Form form, FormContentForm content)
    {
        form.Name = content.Name.Trim();
        form.AfterSending = content.AfterSending.Trim();
        form.SectionId = content.SectionId;
        form.HasLostSection = IsSectionLost(content.SectionId, content.HasLostSection);
        form.Pace = content.Pace;
        form.NameAsk = content.NameAsk;
        form.EmailAsk = content.EmailAsk;
        return form.WriteQuestions(content);
    }

    /// <summary>
    ///     Has <paramref name="question" />, read with its options and those of the field, offer what the Dropdown <paramref name="field" /> it fills offers now; false when it
    ///     does already.
    /// </summary>
    public static bool FollowOptions(this FormQuestion question, CustomField field)
    {
        List<(string, int, long)> before = Shown();
        List<CustomFieldOption> offered = field.Options.OrderBy(option => option.Position).ToList();
        IEnumerable<long?> held = offered.Select(option => question.Options.Find(item => item.FieldOption == option)?.Id);
        foreach ((FormOption option, CustomFieldOption followed) in question.Options.Arrange(held, option => option.Id).Zip(offered))
            (option.Name, option.FieldOption) = (followed.Name, followed);

        return !before.SequenceEqual(Shown());

        List<(string, int, long)> Shown() => question.Options.OrderBy(option => option.Position).Select(option => (option.Name, option.Position, option.Id)).ToList();
    }

    /// <summary>
    ///     Gives <paramref name="form" />, read as <see cref="WithQuestions" /> does, the questions of <paramref name="content" /> in their order and no others; one
    ///     whose id the Form does not have is a new one. Then gives it the way <paramref name="content" /> names tasks.
    /// </summary>
    private static IReadOnlyList<WrittenQuestion> WriteQuestions(this Form form, FormContentForm content)
    {
        List<FormQuestionForm> wanted = content.Questions;
        List<WrittenQuestion> written = new();
        foreach ((FormQuestion question, FormQuestionForm asked) in form.Questions.Arrange(wanted.Select(asked => asked.Id), question => question.Id).Zip(wanted))
        {
            question.Write(asked);
            written.Add(new WrittenQuestion(question, question.WriteOptions(asked)));
        }

        Dictionary<Guid, FormOption> options = written.SelectMany(item => item.Options).ToDictionary();
        foreach ((WrittenQuestion item, FormQuestionForm asked) in written.Zip(wanted))
            item.Question.WriteConditions(asked.ShownFor.Select(key => options[key]).ToHashSet());

        form.WriteName(content, written);
        return written;
    }

    /// <summary>Has <paramref name="form" /> name tasks as <paramref name="content" /> says, the answers among the parts being those of the questions <paramref name="written" />.</summary>
    private static void WriteName(this Form form, FormContentForm content, IReadOnlyList<WrittenQuestion> written)
    {
        form.IsNamedByPattern = content.IsNamedByPattern;
        Dictionary<Guid, FormQuestion> questions = written.Zip(content.Questions).ToDictionary(pair => pair.Second.Key, pair => pair.First.Question);
        List<(FormNamePartKind Kind, FormQuestion? Question)> wanted = content.IsNamedByPattern
            ? content.NameParts.Select(part => (part.Kind, part.Question is { } key ? questions[key] : null)).ToList()
            : [];
        IEnumerable<long?> held = wanted.Select(part => form.NameParts.Find(item => item.Kind == part.Kind && item.Question == part.Question)?.Id);
        foreach ((FormNamePart part, (FormNamePartKind Kind, FormQuestion? Question) named) in form.NameParts.Arrange(held, part => part.Id).Zip(wanted))
            (part.Kind, part.Question) = named;
    }

    private static IQueryable<Form> ForAnswers(this IQueryable<Form> forms) => forms.AsNoTracking().WithQuestions().Include(form => form.Project);

    private static Form RequireOpen(Form form) => form.IsTakingAnswers ? form : throw new RefusedException(Refusal.FormClosed);

    /// <summary>Whether what names the section with <paramref name="sectionId" />, or none for null, is marked as having lost one: only when it names none.</summary>
    private static bool IsSectionLost(long? sectionId, bool hasLostSection) => sectionId is null && hasLostSection;

    private static void Write(this FormQuestion question, FormQuestionForm content)
    {
        question.Kind = content.Kind;
        question.Fills = content.Fills;
        question.CustomFieldId = content.CustomFieldId;
        question.Label = content.Label.ReplaceLineEndings(" ").Trim();
        question.HelpText = content.HelpText.Trim();
        question.IsRequired = content.IsRequired;
        question.IsSectionPicker = content.IsSectionPicker;
        question.MinNumber = content.MinNumber;
        question.MaxNumber = content.MaxNumber;
        question.IsWholeNumber = content.IsWholeNumber;
        question.MaxCharacters = content.MaxCharacters;
    }

    /// <summary>Gives <paramref name="question" /> the options of <paramref name="asked" /> in their order and no others, and answers them by their keys.</summary>
    private static Dictionary<Guid, FormOption> WriteOptions(this FormQuestion question, FormQuestionForm asked)
    {
        IReadOnlyList<FormOptionForm> wanted = asked.Options;
        Dictionary<Guid, FormOption> written = new();
        foreach ((FormOption option, FormOptionForm content) in question.Options.Arrange(wanted.Select(content => content.Id), option => option.Id).Zip(wanted))
        {
            option.Name = question.Kind.HasWordedOptions() ? content.Name.Trim() : string.Empty;
            option.IsYes = content.IsYes;
            option.FieldOptionId = content.FieldOptionId;
            option.TagId = content.TagId;
            option.SectionId = asked.IsSectionPicker ? content.SectionId : null;
            option.HasLostSection = asked.IsSectionPicker && IsSectionLost(content.SectionId, content.HasLostSection);
            written.Add(content.Key, option);
        }

        return written;
    }

    /// <summary>
    ///     Leaves <paramref name="held" /> only the items with <paramref name="wantedIds" />, numbered in that order, with a new item for each id it does not hold; answers them
    ///     in that order.
    /// </summary>
    private static List<TItem> Arrange<TItem>(this List<TItem> held, IEnumerable<long?> wantedIds, Func<TItem, long> idOf) where TItem : class, IPositioned, new()
    {
        Dictionary<long, TItem> left = held.ToDictionary(idOf);
        List<TItem> arranged = new();
        foreach (long? wantedId in wantedIds)
        {
            if (wantedId is not { } id || !left.Remove(id, out TItem? item))
            {
                item = new TItem();
                held.Add(item);
            }

            arranged.Add(item);
        }

        held.RemoveAll(left.ContainsValue);
        PositionedList.Number(arranged);
        return arranged;
    }

    /// <summary>Has <paramref name="question" /> show for <paramref name="options" /> alone, or always when there are none.</summary>
    private static void WriteConditions(this FormQuestion question, HashSet<FormOption> options)
    {
        question.Conditions.RemoveAll(condition => options.All(option => option.Id != condition.OptionId));
        IEnumerable<FormOption> added = options.Where(option => question.Conditions.All(condition => condition.OptionId != option.Id)).ToList();
        question.Conditions.AddRange(added.Select(option => new FormCondition { Option = option }));
    }
}
