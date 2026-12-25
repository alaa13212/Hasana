using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>One question or heading of a Form.</summary>
public sealed record FormQuestionView(long Id, FormQuestionKind Kind, FormAnswerPlace Fills, string Label, string HelpText, bool IsRequired)
{
    public FormAnswerLimits Limits { get; init; }

    /// <summary>The id of the Custom field the answer fills; null for none, and for whoever only fills the Form in.</summary>
    public long? CustomFieldId { get; init; }

    /// <summary>Whether the option picked says which section the task goes in; false for whoever only fills the Form in.</summary>
    public bool IsSectionPicker { get; init; }

    /// <summary>The options the answer is picked among, in the order they are offered; none for a kind without.</summary>
    public IReadOnlyList<FormOptionView> Options { get; init; } = [];

    /// <summary>The ids of the options of one earlier question that show this one when any is picked; none when it always shows.</summary>
    public IReadOnlyList<long> ShownFor { get; init; } = [];

    /// <summary>The questions of <paramref name="form" /> as whoever fills it in sees them, without the fields and Tags they fill and the sections they pick.</summary>
    public static IReadOnlyList<FormQuestionView> ListOf(Form form) => LinkedListOf(form)
        .Select(question => question with { CustomFieldId = null, IsSectionPicker = false, Options = question.Options.Select(option => option.WithoutLinks()).ToList() })
        .ToList();

    /// <summary>The questions of <paramref name="content" /> as whoever fills it in would see them, each question and option with an id that only this list knows.</summary>
    public static IReadOnlyList<FormQuestionView> ListOf(FormContentForm content)
    {
        Dictionary<Guid, long> optionIds = content.Questions.SelectMany(question => question.Options).Select((option, place) => (option.Key, Id: place + 1L)).ToDictionary(pair => pair.Key, pair => pair.Id);
        return content.Questions.Select((question, place) => new FormQuestionView(place + 1, question.Kind, question.Fills, question.Label.Trim(), question.HelpText.Trim(), question.IsRequired)
        {
            Limits = question.ToShape().Limits,
            Options = question.Options.Select(option => FormOptionView.From(option, optionIds[option.Key])).ToList(),
            ShownFor = question.ShownFor.Select(key => optionIds[key]).ToList(),
        }).ToList();
    }

    /// <summary>The questions of <paramref name="form" />, in the order they are asked, each read with its options and conditions.</summary>
    public static IReadOnlyList<FormQuestionView> LinkedListOf(Form form) => form.Questions.OrderBy(question => question.Position)
        .Select(question => new FormQuestionView(question.Id, question.Kind, question.Fills, question.Label, question.HelpText, question.IsRequired)
        {
            Limits = question.Limits,
            CustomFieldId = question.CustomFieldId,
            IsSectionPicker = question.IsSectionPicker,
            Options = FormOptionView.LinkedListOf(question),
            ShownFor = question.Conditions.Select(condition => condition.OptionId).Order().ToList(),
        })
        .ToList();
}
