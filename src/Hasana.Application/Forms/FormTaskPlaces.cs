using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>
///     What a Form's project has for answers to fill: its Custom fields, those off its list included, its Tags with those off its list that options still name, whether the
///     reader may add a field, and whether it is Private, so that answers that fill a field are written into the description too.
/// </summary>
public sealed record FormTaskPlaces(IReadOnlyList<CustomFieldSummary> Fields, IReadOnlyList<FormTag> Tags, bool CanAddFields = false, bool IsPrivate = false)
{
    public static readonly FormTaskPlaces NONE = new([], []);

    /// <summary>The fields on the project's list, in their order.</summary>
    public IReadOnlyList<CustomFieldSummary> ListedFields => Fields.Where(item => item.IsListed).ToList();

    /// <summary>The fields on the project's list a question of <paramref name="kind" /> can fill.</summary>
    public IReadOnlyList<CustomFieldSummary> FieldsFor(FormQuestionKind kind) => Fields.Where(field => field.IsListed && field.Kind == kind.FieldKind()).ToList();

    /// <summary>The field <paramref name="question" /> is linked to, on the project's list or off it; null for none.</summary>
    public CustomFieldSummary? FieldOf(FormQuestionForm question) => Fields.FirstOrDefault(field => field.Id == question.CustomFieldId);

    /// <summary>Whether <paramref name="question" /> is linked to a field that is off the project's list, so that its answer goes into the description.</summary>
    public bool IsFieldMissing(FormQuestionForm question) => question.Fills == FormAnswerPlace.CustomField && FieldOf(question) is not { IsListed: true };

    /// <summary>Whether an option of <paramref name="question" /> adds a Tag on the project's list.</summary>
    public bool AddsTag(FormQuestionForm question) => question.Options.Any(option => Tags.Any(tag => tag.IsListed && tag.Id == option.TagId));
}
