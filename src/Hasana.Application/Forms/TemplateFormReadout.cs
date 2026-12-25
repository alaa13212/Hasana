using Hasana.Application.Filtering;
using Hasana.Domain.Forms;
using Hasana.Domain.ProjectTemplates;

namespace Hasana.Application.Forms;

/// <summary>What a <see cref="FormBuilderView" /> of a project template is made of: the Form, its template with its team and roles, and where its content sends.</summary>
public readonly record struct TemplateFormReadout(ProjectTemplatePart Part, ProjectTemplate Template, FormTarget Target)
{
    /// <summary>The words the questions a Form starts with have.</summary>
    public required FormStartingWords Words { get; init; }

    /// <summary>What answers can fill.</summary>
    public required FormTaskPlaces Places { get; init; }

    /// <summary>Every team, by name.</summary>
    public required IReadOnlyList<FilterChoice> Teams { get; init; }

    /// <summary>The name of the deleted team the content sent to before nobody; null for none.</summary>
    public required string? DeletedTeamName { get; init; }
}
