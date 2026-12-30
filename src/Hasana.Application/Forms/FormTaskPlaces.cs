using Hasana.Application.Filtering;
using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Forms;

/// <summary>
///     What a Form's project has for answers to fill: its Custom fields and its Tags, those taken off its lists included, its sections, whether the reader may add a field, and whether it is
///     Private.
/// </summary>
public sealed record FormTaskPlaces(IReadOnlyList<CustomFieldSummary> Fields, IReadOnlyList<FormTag> Tags, bool CanAddFields = false, bool IsPrivate = false)
{
    public static readonly FormTaskPlaces NONE = new([], []);

    /// <summary>The project's sections, in their order, one of which an answer may pick.</summary>
    public IReadOnlyList<FilterChoice> Sections { get; init; } = [];

    /// <summary>The fields on the project's list, in their order.</summary>
    public IReadOnlyList<CustomFieldSummary> ListedFields => Fields.Where(item => item.IsListed).ToList();

    /// <summary>What <paramref name="project" /> has for answers to fill.</summary>
    public static FormTaskPlaces In(Project project, FormTaskPlacesReadout readout) =>
        new(readout.Fields, readout.Tags, readout.CanAddFields, project.Visibility == ItemVisibility.Private) { Sections = readout.Sections };

    /// <summary>The <paramref name="fields" /> and <paramref name="tags" /> questions are checked against, without their project's sections and rights.</summary>
    public static FormTaskPlaces ToCheck(IReadOnlyList<CustomFieldSummary> fields, IReadOnlyList<FormTag> tags) => new(fields, tags);

    /// <summary>What <paramref name="template" />, read with its sections and Tags, has for answers to fill, <paramref name="fields" /> being its Custom fields.</summary>
    public static FormTaskPlaces In(ProjectTemplate template, IReadOnlyList<CustomField> fields) =>
        new(fields.Select(field => CustomFieldSummary.From(field)).ToList(), template.Tags.OrderBy(listed => listed.Tag.Name, StringComparer.OrdinalIgnoreCase).Select(listed => FormTag.From(listed)).ToList(),
            IsPrivate: template.ProjectVisibility == ItemVisibility.Private)
        {
            Sections = template.Sections.OrderBy(section => section.Position).Select(FilterChoice.From).ToList(),
        };

    /// <summary>The fields on the project's list a question of <paramref name="kind" /> can fill.</summary>
    public IReadOnlyList<CustomFieldSummary> FieldsFor(FormQuestionKind kind) => Fields.Where(field => field.IsListed && field.Kind == kind.FieldKind()).ToList();

    /// <summary>The field <paramref name="question" /> is linked to, on the project's list or off it; null for none.</summary>
    public CustomFieldSummary? FieldOf(FormQuestionForm question) => Fields.FirstOrDefault(field => field.Id == question.CustomFieldId);

    /// <summary>Whether <paramref name="question" /> is linked to a field that is off the project's list.</summary>
    public bool IsFieldMissing(FormQuestionForm question) => question.Fills == FormAnswerPlace.CustomField && FieldOf(question) is not { IsListed: true };

    /// <summary>Whether an option of <paramref name="question" /> adds a Tag that is off the project's list.</summary>
    public bool IsTagMissing(FormQuestionForm question) => question.Options.Any(option => option.TagId is { } id && !Tags.Any(tag => tag.IsListed && tag.Id == id));

    /// <summary>Whether <paramref name="question" /> has options and a Tag they can add: one on the project's list, or one an option adds already.</summary>
    public bool OffersTags(FormQuestionForm question) => question.Kind.HasOptions() && Tags.Any(tag => tag.IsListed || question.Options.Any(option => option.TagId == tag.Id));

    /// <summary>Whether an option of <paramref name="question" /> adds a Tag on the project's list.</summary>
    public bool AddsTag(FormQuestionForm question) => question.Options.Any(option => Tags.Any(tag => tag.IsListed && tag.Id == option.TagId));
}

/// <summary>What is read beside a project for the places of its Forms: its Custom fields, its Tags, its sections, and whether the reader may add a field.</summary>
public readonly record struct FormTaskPlacesReadout(IReadOnlyList<CustomFieldSummary> Fields, IReadOnlyList<FormTag> Tags, IReadOnlyList<FilterChoice> Sections, bool CanAddFields);
