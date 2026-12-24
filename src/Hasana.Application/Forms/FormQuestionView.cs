using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>One question or heading of a Form.</summary>
public sealed record FormQuestionView(long Id, FormQuestionKind Kind, FormAnswerPlace Fills, string Label, string HelpText, bool IsRequired)
{
    public FormAnswerLimits Limits { get; init; }

    /// <summary>The options the answer is picked among, in the order they are offered; none for a kind without.</summary>
    public IReadOnlyList<FormOptionView> Options { get; init; } = [];

    /// <summary>The ids of the options of one earlier question that show this one when any is picked; none when it always shows.</summary>
    public IReadOnlyList<long> ShownFor { get; init; } = [];

    /// <summary>The questions of <paramref name="form" />, in the order they are asked, each read with its options and conditions.</summary>
    public static IReadOnlyList<FormQuestionView> ListOf(Form form) => form.Questions.OrderBy(question => question.Position)
        .Select(question => new FormQuestionView(question.Id, question.Kind, question.Fills, question.Label, question.HelpText, question.IsRequired)
        {
            Limits = question.Limits,
            Options = FormOptionView.ListOf(question),
            ShownFor = question.Conditions.Select(condition => condition.OptionId).Order().ToList(),
        })
        .ToList();
}
