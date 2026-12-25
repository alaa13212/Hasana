using Hasana.Application.Filtering;
using Hasana.Application.Tasks;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Tasks;

namespace Hasana.Application.TaskTemplates;

/// <summary>What the project template with <paramref name="ProjectTemplateId" /> has for the tasks of its Task templates: its roles, Custom fields and Tags.</summary>
public sealed record TemplateOwnLists(long ProjectTemplateId, IReadOnlyList<FilterChoice> Roles, IReadOnlyList<CustomFieldSummary> Fields, IReadOnlyList<TagSummary> Tags)
{
    /// <summary>What <paramref name="template" />, read with its roles and Tags, has, <paramref name="fields" /> being its Custom fields.</summary>
    public static TemplateOwnLists From(ProjectTemplate template, IReadOnlyList<CustomField> fields) => new(
        template.Id,
        template.Roles.OrderBy(role => role.Position).Select(FilterChoice.From).ToList(),
        fields.Select(CustomFieldSummary.From).ToList(),
        template.Tags.Select(listed => TagSummary.From(listed.Tag)).OrderBy(tag => tag.Name, StringComparer.OrdinalIgnoreCase).ToList());
}
