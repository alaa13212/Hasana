using System.Globalization;
using Hasana.Application.Forms;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Markdig.Syntax;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Writes a filled in Form as the description of the task it makes.</summary>
internal static class FormFillingExtensions
{
    private const string PARAGRAPH_BREAK = "\n\n";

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
        _ => throw new ArgumentOutOfRangeException(nameof(answer), answer.Question.Kind, null),
    };

    /// <summary><paramref name="markdown" /> with the block of code it ends in closed.</summary>
    private static string WithClosedCode(this string markdown) =>
        markdown.ParseMarkdown().LastChild is FencedCodeBlock { ClosingFencedCharCount: 0 } code
            ? $"{markdown}\n{new string(code.FencedChar, code.OpeningFencedCharCount)}"
            : markdown;
}
