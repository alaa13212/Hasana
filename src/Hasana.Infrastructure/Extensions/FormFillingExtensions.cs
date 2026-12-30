using System.Globalization;
using Hasana.Application.Extensions;
using Hasana.Application.Forms;
using Hasana.Application.RichText;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Localisation;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Forms;
using Hasana.Infrastructure.RichText;
using Markdig.Syntax;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Writes a filled in Form as the description of the task it makes, or below that of the task it is filled in on.</summary>
internal static class FormFillingExtensions
{
    private const string PARAGRAPH_BREAK = "\n\n";

    private const string SENDER_NAME_KEY = "SenderName";
    private const string SENDER_EMAIL_KEY = "SenderEmail";
    private const string YES_KEY = "Yes";
    private const string NO_KEY = "No";
    private const string HOURS_KEY = "DurationHours";
    private const string MINUTES_KEY = "DurationMinutes";

    /// <summary>What a block of code that must be closed starts with, whatever its length.</summary>
    private static readonly string[] CODE_FENCES = ["```", "~~~"];

    /// <summary>
    ///     The Markdown of the name and email of someone without an account, then of the answer that opens the description, then of the others, each but that one under its question
    ///     in bold; empty when there is none. <paramref name="read" /> reads the syntax tree of an answer.
    /// </summary>
    public static string ToDescription(this FormOutcome outcome, Func<string, MarkdownDocument> read)
    {
        IEnumerable<string> written = outcome.Written.Select(answer => UnderQuestion(answer.Question.Label, MarkdownOf(answer, read)));
        return string.Join(PARAGRAPH_BREAK, outcome.ContactLines().Concat(outcome.Opening is { } opening ? written.Prepend(MarkdownOf(opening, read)) : written));
    }

    /// <summary><paramref name="markdown" />, which <paramref name="read" /> reads the syntax tree of, with <paramref name="answers" /> in a block below it.</summary>
    public static string WithBelow(this string markdown, string answers, Func<string, MarkdownDocument> read) =>
        string.IsNullOrWhiteSpace(markdown) ? answers : $"{markdown.TrimEnd().WithClosedCode(read)}{PARAGRAPH_BREAK}{answers}";

    /// <summary>
    ///     <paramref name="answers" /> to <paramref name="form" />, those to long text questions as blocks of code when reading them takes more than <paramref name="work" />. One blank or too
    ///     long for any question is not read.
    /// </summary>
    public static IReadOnlyCollection<SubmittedAnswer> Untangled(this IReadOnlyCollection<SubmittedAnswer> answers, Form form, ParseWork work)
    {
        HashSet<long> longTextIds = form.Questions.Where(question => question.Kind == FormQuestionKind.LongText).Select(question => question.Id).ToHashSet();
        foreach (SubmittedAnswer answer in answers.Where(IsRead))
            answer.Text!.ParseMarkdown(work);

        return work.IsOver ? answers.Select(answer => IsRead(answer) ? answer.WithText(answer.Text!.ToCodeBlock()) : answer).ToList() : answers;

        bool IsRead(SubmittedAnswer answer) => longTextIds.Contains(answer.QuestionId) && !string.IsNullOrWhiteSpace(answer.Text) && answer.Text.Length <= TaskItem.MAX_DESCRIPTION_LENGTH;
    }

    /// <summary>The plain words of <paramref name="answer" />, given to a question of a kind that a name can hold, on one line.</summary>
    public static string ToLine(this QuestionAnswer answer) => answer.Question.Kind switch
    {
        FormQuestionKind.ShortText => answer.Line.ReplaceLineEndings(" ").Trim(),
        FormQuestionKind.Number => answer.Number!.Value.ToGroupedString(CultureInfo.InvariantCulture),
        FormQuestionKind.Date => answer.Date!.Value.ToIsoDate(),
        FormQuestionKind.Duration => Duration.Write(answer.Seconds!.Value, UnitsIn(LanguageOf(answer.Question.Label))),
        FormQuestionKind.SingleChoice => answer.PickedOptions.Single().Name,
        FormQuestionKind.YesNo => FormStrings.Get(answer.PickedOptions.Single().IsYes == true ? YES_KEY : NO_KEY, LanguageOf(answer.Question.Label)),
        _ => throw new ArgumentOutOfRangeException(nameof(answer), answer.Question.Kind, null),
    };

    /// <summary>The listed language <paramref name="words" /> read in the direction of; the workspace default for words without letters.</summary>
    public static Language LanguageOf(string words) =>
        Language.LISTED.FirstOrDefault(language => language.Direction == WordTally.Of(words).Direction) ?? Language.WORKSPACE_DEFAULT;

    private static DurationUnits UnitsIn(Language language) => new(FormStrings.Get(HOURS_KEY, language), FormStrings.Get(MINUTES_KEY, language));

    private static string UnderQuestion(string question, string answer) => $"**{question.ToMarkdownLine()}**{PARAGRAPH_BREAK}{answer}";

    /// <summary>The name and the email given by someone without an account, less an empty one, each under its question.</summary>
    private static IEnumerable<string> ContactLines(this FormOutcome outcome)
    {
        if (outcome.Contact is not { } contact)
            return [];

        return new[] { (Key: SENDER_NAME_KEY, Answer: contact.Name), (Key: SENDER_EMAIL_KEY, Answer: contact.Email) }.Where(given => given.Answer.Length > 0)
            .Select(given => UnderQuestion(FormStrings.Get(given.Key, outcome.Language), given.Answer.ToMarkdownLine()));
    }

    private static string MarkdownOf(QuestionAnswer answer, Func<string, MarkdownDocument> read) => answer.Question.Kind switch
    {
        FormQuestionKind.LongText => answer.Text.ReplaceLineEndings("\n").Trim('\n').TrimEnd().WithClosedCode(read),
        FormQuestionKind.MultipleChoice => string.Join('\n', answer.PickedOptions.Select(option => $"- {option.Name.ToMarkdownLine()}")),
        FormQuestionKind.Date => answer.ToLine(),
        _ => answer.ToLine().ToMarkdownLine(),
    };

    /// <summary><paramref name="markdown" /> with the block of code it ends in closed.</summary>
    private static string WithClosedCode(this string markdown, Func<string, MarkdownDocument> read) =>
        CODE_FENCES.Any(markdown.Contains) && read(markdown).LastChild is FencedCodeBlock { ClosingFencedCharCount: 0 } code
            ? $"{markdown}\n{new string(code.FencedChar, code.OpeningFencedCharCount)}"
            : markdown;
}
