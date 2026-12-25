using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.ProjectTemplates;

/// <summary>A Custom field the projects made from a template start with; no two fields of a template share a name, ignoring case.</summary>
[Index(nameof(ProjectTemplateId), nameof(Position))]
public sealed class ProjectTemplateField : IValueField<ProjectTemplateFieldOption>
{
    public long Id { get; set; }

    public long ProjectTemplateId { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    public CustomFieldKind Kind { get; set; }

    /// <summary>Where the field stands among its template's fields, counting from 1.</summary>
    public int Position { get; set; }

    public ProjectTemplate ProjectTemplate { get; set; } = null!;

    /// <summary>The options of a Dropdown field, in the order they are offered; empty for the other kinds.</summary>
    public List<ProjectTemplateFieldOption> Options { get; set; } = new();

    /// <summary>
    ///     Has the field, read with its options, offer <paramref name="names" /> in their order. An option stays itself under its own name, ignoring case, or else at its place; the others go.
    /// </summary>
    public void OfferOptions(IReadOnlyList<string> names)
    {
        List<ProjectTemplateFieldOption> left = Options.OrderBy(option => option.Position).ToList();
        ProjectTemplateFieldOption?[] offered = names.Select(name => left.Find(option => string.Equals(option.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))).ToArray();
        for (int index = 0; index < names.Count; index++)
        {
            ProjectTemplateFieldOption? option = offered[index] ?? left.ElementAtOrDefault(index);
            if (option is null || offered.Where((other, place) => place != index).Contains(option))
                Options.Add(option = new ProjectTemplateFieldOption());

            offered[index] = option;
            (option.Name, option.Position) = (names[index].Trim(), index + 1);
        }

        Options.RemoveAll(option => !offered.Contains(option));
    }

    /// <summary>The field, read with its options, as the project made from the template has it, under the same ids.</summary>
    public CustomField ToCustomField() => new()
    {
        Id = Id,
        ProjectId = ProjectTemplate.NEW_PROJECT_ID,
        Name = Name,
        Kind = Kind,
        Position = Position,
        Options = Options.OrderBy(option => option.Position)
            .Select(option => new CustomFieldOption { Id = option.Id, CustomFieldId = Id, Name = option.Name, Position = option.Position }).ToList(),
    };
}
