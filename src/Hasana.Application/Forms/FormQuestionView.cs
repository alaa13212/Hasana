using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>One question or heading of a Form.</summary>
public sealed record FormQuestionView(long Id, FormQuestionKind Kind, FormAnswerPlace Fills, string Label, string HelpText, bool IsRequired)
{
    /// <summary>The questions of <paramref name="form" />, in the order they are asked.</summary>
    public static IReadOnlyList<FormQuestionView> ListOf(Form form) => form.Questions.OrderBy(question => question.Position)
        .Select(question => new FormQuestionView(question.Id, question.Kind, question.Fills, question.Label, question.HelpText, question.IsRequired))
        .ToList();
}
