using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class ProjectTemplateExtensions
{
    /// <summary><paramref name="templates" /> with their team and what the Forms, Rules and Task templates in them name: sections, Custom fields and their options, Tags and roles.</summary>
    public static IQueryable<ProjectTemplate> WithSetup(this IQueryable<ProjectTemplate> templates) => templates
        .Include(template => template.Team)
        .Include(template => template.Sections.OrderBy(section => section.Position))
        .Include(template => template.Fields.OrderBy(field => field.Position)).ThenInclude(field => field.Options.OrderBy(option => option.Position))
        .Include(template => template.Tags).ThenInclude(listed => listed.Tag)
        .Include(template => template.Roles.OrderBy(role => role.Position))
        .Include(template => template.Parts.Where(part => part.Kind == ProjectTemplatePartKind.Form).OrderBy(part => part.Position))
        .AsSplitQuery();

    /// <summary>The Custom fields of <paramref name="template" />, read with their options, as the project made from it has them, under the same ids.</summary>
    public static List<CustomField> OwnFields(this ProjectTemplate template) => template.Fields.Select(field => field.ToCustomField()).ToList();
}
