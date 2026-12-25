using Hasana.Application.Tasks;
using Hasana.Domain;
using Hasana.Domain.ProjectTemplates;

namespace Hasana.Application.ProjectTemplates;

/// <summary>A Custom field of a project template: its name, its kind and, for a Dropdown, its options.</summary>
public sealed class TemplateFieldForm : NewFieldFormBase, INamed
{
    /// <summary>The id of the field the template has; null for a new one.</summary>
    public long? Id { get; set; }

    long INamed.Id => Id ?? 0;

    /// <summary>The answers that keep <paramref name="field" />, read with its options, as it is.</summary>
    public static TemplateFieldForm From(ProjectTemplateField field) => new()
    {
        Id = field.Id,
        Name = field.Name,
        Kind = field.Kind,
        OptionNames = field.Options.OrderBy(option => option.Position).Select(option => option.Name).ToList(),
    };
}
