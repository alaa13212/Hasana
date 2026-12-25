using System.Globalization;
using Hasana.Application.Extensions;
using Hasana.Application.Forms;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Localisation;
using Hasana.Infrastructure.Forms;
using Hasana.Infrastructure.RichText;
using Markdig.Syntax;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Writes a filled in Form as the description of the task it makes.</summary>
internal static class FormFillingExtensions
{
    private const string PARAGRAPH_BREAK = "\n\n";

    private const string SENDER_NAME_KEY = "SenderName";
    private const string SENDER_EMAIL_KEY = "SenderEmail";
    private const string YES_KEY = "Yes";
    private const string NO_KEY = "No";

    /// <summary>
    ///     The Markdown of the name and email of someone without an account, then of the answer that opens the description, then of the others, each but that one under its question
    ///     in bold; empty when there is none. What someone without an account sent has no link to anything in Hasana.
    /// </summary>
    public static string ToDescription(this FormOutcome outcome, CancellationToken cancellationToken)
    {
        IEnumerable<string> written = outcome.Written.Select(answer => UnderQuestion(answer.Question.Label, MarkdownOf(answer, cancellationToken)));
        string description = string.Join(PARAGRAPH_BREAK, outcome.ContactLines().Concat(outcome.Opening is { } opening ? written.Prepend(MarkdownOf(opening, cancellationToken)) : written));
        return outcome.Contact is null ? description : description.WithoutHasanaLinks(cancellationToken);
    }

    /// <summary>The plain words of <paramref name="answer" />, given to a question of a kind that a name can hold, on one line.</summary>
    public static string ToLine(this QuestionAnswer answer) => answer.Question.Kind switch
    {
        FormQuestionKind.ShortText => answer.Line.ReplaceLineEndings(" ").Trim(),
        FormQuestionKind.Number => answer.Number!.Value.ToGroupedString(CultureInfo.InvariantCulture),
        FormQuestionKind.Date => answer.Date!.Value.ToIsoDate(),
        FormQuestionKind.SingleChoice => answer.PickedOptions.Single().Name,
        FormQuestionKind.YesNo => FormStrings.Get(answer.PickedOptions.Single().IsYes == true ? YES_KEY : NO_KEY, LanguageOf(answer.Question.Label)),
        _ => throw new ArgumentOutOfRangeException(nameof(answer), answer.Question.Kind, null),
    };

    /// <summary>The listed language <paramref name="words" /> read in the direction of; the workspace default for words without letters.</summary>
    public static Language LanguageOf(string words) =>
        Language.LISTED.FirstOrDefault(language => language.Direction == WordTally.Of(words).Direction) ?? Language.WORKSPACE_DEFAULT;

    private static string UnderQuestion(string question, string answer) => $"**{question.ToMarkdownLine()}**{PARAGRAPH_BREAK}{answer}";

    /// <summary>The name and the email given by someone without an account, less an empty one, each under its question.</summary>
    private static IEnumerable<string> ContactLines(this FormOutcome outcome)
    {
        if (outcome.Contact is not { } contact)
            return [];

        return new[] { (Key: SENDER_NAME_KEY, Answer: contact.Name), (Key: SENDER_EMAIL_KEY, Answer: contact.Email) }.Where(given => given.Answer.Length > 0)
            .Select(given => UnderQuestion(FormStrings.Get(given.Key, outcome.Language), given.Answer.ToMarkdownLine()));
    }

    private static string MarkdownOf(QuestionAnswer answer, CancellationToken cancellationToken) => answer.Question.Kind switch
    {
        FormQuestionKind.LongText => answer.Text.ReplaceLineEndings("\n").Trim('\n').TrimEnd().WithClosedCode(cancellationToken),
        FormQuestionKind.MultipleChoice => string.Join('\n', answer.PickedOptions.Select(option => $"- {option.Name.ToMarkdownLine()}")),
        FormQuestionKind.Date => answer.ToLine(),
        _ => answer.ToLine().ToMarkdownLine(),
    };

    /// <summary><paramref name="markdown" /> with the block of code it ends in closed.</summary>
    private static string WithClosedCode(this string markdown, CancellationToken cancellationToken) =>
        markdown.ParseMarkdown(cancellationToken).LastChild is FencedCodeBlock { ClosingFencedCharCount: 0 } code
            ? $"{markdown}\n{new string(code.FencedChar, code.OpeningFencedCharCount)}"
            : markdown;
}
