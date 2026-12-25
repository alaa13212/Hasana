using System.Linq.Expressions;
using Hasana.Domain;
using Hasana.Domain.ProjectTemplates;

namespace Hasana.Application.ProjectTemplates;

/// <summary>A Form of a project template as a list shows it.</summary>
/// <param name="IsOffered">Whether opening it in a new project offers it too.</param>
public sealed record TemplateFormSummary(long Id, string Name, bool IsOffered) : INamed
{
    /// <summary>The summary of a part that is a Form, as the database reads it.</summary>
    public static readonly Expression<Func<ProjectTemplatePart, TemplateFormSummary>> FROM_PART = part => new TemplateFormSummary(part.Id, part.Name, part.IsOn);
}
