using System.Globalization;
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

    private const string YES_KEY = "Yes";
    private const string NO_KEY = "No";

    /// <summary>A number with a comma between thousands and as many decimals as it has.</summary>
    private const string NUMBER_FORMAT = "#,##0.############################";

    /// <summary>The Markdown of the answers that fill the description, each under its question in bold; empty when there is none.</summary>
    public static string ToDescription(this FormFilling filling) => string.Join(PARAGRAPH_BREAK, filling.Answers
        .Where(answer => answer.Question.Fills == FormAnswerPlace.Description && answer.IsGiven)
        .Select(answer => $"**{answer.Question.Label.ToMarkdownLine()}**{PARAGRAPH_BREAK}{MarkdownOf(answer)}"));

    private static string MarkdownOf(QuestionAnswer answer) => answer.Question.Kind switch
    {
        FormQuestionKind.ShortText => answer.Line.ToMarkdownLine(),
        FormQuestionKind.LongText => answer.Text.ReplaceLineEndings("\n").Trim('\n').TrimEnd().WithClosedCode(),
        FormQuestionKind.Number => answer.Number!.Value.ToString(NUMBER_FORMAT, CultureInfo.InvariantCulture).ToMarkdownLine(),
        FormQuestionKind.Date => answer.Date!.Value.ToIsoDate(),
        FormQuestionKind.SingleChoice => answer.PickedOptions.Single().Name.ToMarkdownLine(),
        FormQuestionKind.MultipleChoice => string.Join('\n', answer.PickedOptions.Select(option => $"- {option.Name.ToMarkdownLine()}")),
        FormQuestionKind.YesNo => FormStrings.Get(answer.PickedOptions.Single().IsYes == true ? YES_KEY : NO_KEY, LanguageOf(answer.Question.Label)),
        _ => throw new ArgumentOutOfRangeException(nameof(answer), answer.Question.Kind, null),
    };

    /// <summary>The listed language <paramref name="words" /> read in the direction of; the workspace default for words without letters.</summary>
    private static Language LanguageOf(string words) =>
        Language.LISTED.FirstOrDefault(language => language.Direction == WordTally.Of(words).Direction) ?? Language.WORKSPACE_DEFAULT;

    /// <summary><paramref name="markdown" /> with the block of code it ends in closed.</summary>
    private static string WithClosedCode(this string markdown) =>
        markdown.ParseMarkdown().LastChild is FencedCodeBlock { ClosingFencedCharCount: 0 } code
            ? $"{markdown}\n{new string(code.FencedChar, code.OpeningFencedCharCount)}"
            : markdown;
}
