using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Positions;
using Hasana.Infrastructure.Forms;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Reads and writes the questions of Forms with their options and conditions.</summary>
internal static class FormWritingExtensions
{
    /// <summary><paramref name="forms" />, each with its questions, their options and their conditions.</summary>
    public static IQueryable<Form> WithQuestions(this IQueryable<Form> forms) => forms
        .Include(form => form.Questions).ThenInclude(question => question.Options)
        .Include(form => form.Questions).ThenInclude(question => question.Conditions)
        .AsSplitQuery();

    /// <summary>The Form of <paramref name="forms" /> with <paramref name="formId" />, its project and its questions, not tracked; refuses unless it takes answers.</summary>
    public static async Task<Form> FindOpenAsync(this IQueryable<Form> forms, long formId, CancellationToken cancellationToken)
    {
        Form form = await forms.AsNoTracking().WithQuestions().Include(item => item.Project).SingleOrDefaultAsync(item => item.Id == formId, cancellationToken)
                    ?? throw new RefusedException(Refusal.UnknownForm);
        return form.IsTakingAnswers ? form : throw new RefusedException(Refusal.FormClosed);
    }

    /// <summary>
    ///     Gives <paramref name="form" />, read as <see cref="WithQuestions" /> does, the questions <paramref name="wanted" /> in their order and no others; one whose
    ///     id the Form does not have is a new one.
    /// </summary>
    public static IReadOnlyList<WrittenQuestion> WriteQuestions(this Form form, IReadOnlyList<FormQuestionForm> wanted)
    {
        List<WrittenQuestion> written = new();
        foreach ((FormQuestion question, FormQuestionForm content) in form.Questions.Arrange(wanted.Select(content => content.Id), question => question.Id).Zip(wanted))
        {
            question.Write(content);
            written.Add(new WrittenQuestion(question, question.WriteOptions(content.Options)));
        }

        Dictionary<Guid, FormOption> options = written.SelectMany(item => item.Options).ToDictionary();
        foreach ((WrittenQuestion item, FormQuestionForm content) in written.Zip(wanted))
            item.Question.WriteConditions(content.ShownFor.Select(key => options[key]).ToHashSet());

        return written;
    }

    private static void Write(this FormQuestion question, FormQuestionForm content)
    {
        question.Kind = content.Kind;
        question.Fills = content.Fills;
        question.Label = content.Label.ReplaceLineEndings(" ").Trim();
        question.HelpText = content.HelpText.Trim();
        question.IsRequired = content.IsRequired;
        question.MinNumber = content.MinNumber;
        question.MaxNumber = content.MaxNumber;
        question.IsWholeNumber = content.IsWholeNumber;
        question.MaxCharacters = content.MaxCharacters;
    }

    /// <summary>Gives <paramref name="question" /> the options <paramref name="wanted" /> in their order and no others, and answers them by their keys.</summary>
    private static Dictionary<Guid, FormOption> WriteOptions(this FormQuestion question, IReadOnlyList<FormOptionForm> wanted)
    {
        Dictionary<Guid, FormOption> written = new();
        foreach ((FormOption option, FormOptionForm content) in question.Options.Arrange(wanted.Select(content => content.Id), option => option.Id).Zip(wanted))
        {
            option.Name = question.Kind.HasWordedOptions() ? content.Name.Trim() : string.Empty;
            option.IsYes = content.IsYes;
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
