using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>One answer a question offers: its words, or for a yes or no question which of the two it is, its words then empty.</summary>
public sealed record FormOptionView(long Id, string Name, bool? IsYes = null)
{
    /// <summary>The id of the option of a Dropdown field picking this one sets; null for none, and for whoever only fills the Form in.</summary>
    public long? FieldOptionId { get; init; }

    /// <summary>The id of the Tag picking the option adds; null for none, and for whoever only fills the Form in.</summary>
    public long? TagId { get; init; }

    /// <summary>The id of the section picking the option puts the task in; null for the Form's own, and for whoever only fills the Form in.</summary>
    public long? SectionId { get; init; }

    /// <summary>Whether the section picking the option put the task in was removed and none was chosen since; false for whoever only fills the Form in.</summary>
    public bool HasLostSection { get; init; }

    /// <summary>The options of <paramref name="question" />, in the order they are offered.</summary>
    public static IReadOnlyList<FormOptionView> LinkedListOf(FormQuestion question) => question.Options.OrderBy(option => option.Position)
        .Select(option => new FormOptionView(option.Id, option.Name, option.IsYes) { FieldOptionId = option.FieldOptionId, TagId = option.TagId, SectionId = option.SectionId, HasLostSection = option.HasLostSection })
        .ToList();

    /// <summary>The option <paramref name="option" />, not saved yet, with <paramref name="id" /> and without what it fills.</summary>
    public static FormOptionView From(FormOptionForm option, long id) => new(id, option.Name.Trim(), option.IsYes);

    /// <summary>The option without what it fills.</summary>
    public FormOptionView WithoutLinks() => this with { FieldOptionId = null, TagId = null, SectionId = null, HasLostSection = false };
}
