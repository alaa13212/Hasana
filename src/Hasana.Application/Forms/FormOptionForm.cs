using Hasana.Domain;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>
///     An option of a question as it is saved: what other questions of the Form name it by, the id of one the question has or null for a new one, its words, which answer
///     to a yes or no question it is, the id of the option of a Dropdown field it sets, that of the Tag it adds, and that of the section it
///     picks.
/// </summary>
public sealed record FormOptionForm(Guid Key, long? Id, string Name, bool? IsYes = null, long? FieldOptionId = null, long? TagId = null) : INamed
{
    /// <summary>The id of the section the task goes in when the option is picked; null for the Form's own.</summary>
    public long? SectionId { get; init; }

    /// <summary>Whether the section it picked was removed and none was chosen since.</summary>
    public bool HasLostSection { get; init; }

    long INamed.Id => Id ?? 0;

    /// <summary>An option without words yet.</summary>
    public static FormOptionForm New(bool? isYes = null) => new(Guid.NewGuid(), null, string.Empty, isYes);

    /// <summary>The option <paramref name="option" />, to be changed.</summary>
    public static FormOptionForm From(FormOptionView option) => new(Guid.NewGuid(), option.Id, option.Name, option.IsYes, option.FieldOptionId, option.TagId) { SectionId = option.SectionId, HasLostSection = option.HasLostSection };

    /// <summary>The option picking the section with <paramref name="sectionId" />, or the Form's own for null.</summary>
    public FormOptionForm PlacedIn(long? sectionId) => this with { SectionId = sectionId, HasLostSection = false };

    /// <summary>The option picking the section <paramref name="saved" /> picks, or marked as it is.</summary>
    public FormOptionForm PlacedAs(FormOptionView saved) => this with { SectionId = saved.SectionId, HasLostSection = saved.HasLostSection };

    /// <summary>The option without the section it picked, which is gone.</summary>
    public FormOptionForm WithoutSection() => this with { SectionId = null, HasLostSection = true };

    /// <summary>The option, apart from its words.</summary>
    public FormOptionShape ToShape() => new(Key, IsYes, FieldOptionId);
}
