using Hasana.Application.Tasks;
using Hasana.Domain;
using Hasana.Domain.ProjectTemplates;

namespace Hasana.Application.ProjectTemplates;

/// <summary>A Custom field of a project template: its name, its kind and, for a Dropdown, its options.</summary>
public sealed class TemplateFieldForm : NewFieldFormBase, INamed
{
    long INamed.Id => 0;

    /// <summary>The answers that keep <paramref name="field" /> as it is.</summary>
    public static TemplateFieldForm From(ProjectTemplateField field) => new() { Name = field.Name, Kind = field.Kind, OptionNames = field.OptionNames };
}
