using Hasana.Application.Forms;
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

    /// <summary>
    ///     Gives <paramref name="form" />, read as <see cref="WithQuestions" /> does, the questions <paramref name="wanted" /> in their order and no others; one whose
    ///     id the Form does not have is a new one.
    /// </summary>
    public static IReadOnlyList<WrittenQuestion> WriteQuestions(this Form form, IReadOnlyList<FormQuestionForm> wanted)
    {
        Dictionary<long, FormQuestion> left = form.Questions.ToDictionary(question => question.Id);
        List<WrittenQuestion> written = new();
        foreach (FormQuestionForm content in wanted)
        {
            if (content.Id is not { } id || !left.Remove(id, out FormQuestion? question))
            {
                question = new FormQuestion();
                form.Questions.Add(question);
            }

            question.Write(content);
            written.Add(new WrittenQuestion(question, question.WriteOptions(content.Options)));
        }

        form.Questions.RemoveAll(left.ContainsValue);
        PositionedList.Number(written.Select(item => item.Question));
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
        Dictionary<long, FormOption> left = question.Options.ToDictionary(option => option.Id);
        Dictionary<Guid, FormOption> written = new();
        List<FormOption> ordered = new();
        foreach (FormOptionForm content in wanted)
        {
            if (content.Id is not { } id || !left.Remove(id, out FormOption? option))
            {
                option = new FormOption();
                question.Options.Add(option);
            }

            option.Name = question.Kind.HasWordedOptions() ? content.Name.Trim() : string.Empty;
            option.IsYes = content.IsYes;
            written.Add(content.Key, option);
            ordered.Add(option);
        }

        question.Options.RemoveAll(left.ContainsValue);
        PositionedList.Number(ordered);
        return written;
    }

    /// <summary>Has <paramref name="question" /> show for <paramref name="options" /> alone, or always when there are none.</summary>
    private static void WriteConditions(this FormQuestion question, HashSet<FormOption> options)
    {
        question.Conditions.RemoveAll(condition => options.All(option => option.Id != condition.OptionId));
        IEnumerable<FormOption> added = options.Where(option => question.Conditions.All(condition => condition.OptionId != option.Id)).ToList();
        question.Conditions.AddRange(added.Select(option => new FormCondition { Option = option }));
    }
}
