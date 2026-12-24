using Hasana.Domain;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>
///     An option of a question as it is saved: what other questions of the Form name it by, the id of one the question has or null for a new one, its words, which answer
///     to a yes or no question it is, the id of the option of a Dropdown field it sets, and that of the Tag it adds.
/// </summary>
public sealed record FormOptionForm(Guid Key, long? Id, string Name, bool? IsYes = null, long? FieldOptionId = null, long? TagId = null) : INamed
{
    long INamed.Id => Id ?? 0;

    /// <summary>An option without words yet.</summary>
    public static FormOptionForm New(bool? isYes = null) => new(Guid.NewGuid(), null, string.Empty, isYes);

    /// <summary>The option <paramref name="option" />, to be changed.</summary>
    public static FormOptionForm From(FormOptionView option) => new(Guid.NewGuid(), option.Id, option.Name, option.IsYes, option.FieldOptionId, option.TagId);

    /// <summary>The option, apart from its words.</summary>
    public FormOptionShape ToShape() => new(Key, IsYes, FieldOptionId);
}
