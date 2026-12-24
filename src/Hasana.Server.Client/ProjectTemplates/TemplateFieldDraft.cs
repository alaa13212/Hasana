using Hasana.Application.ProjectTemplates;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.ProjectTemplates;

/// <summary>A Custom field of a project template as its editor lists it, known by an id that only the open editor uses.</summary>
public sealed record TemplateFieldDraft(long Id, string Name, CustomFieldKind Kind, IReadOnlyList<CustomFieldOptionSummary> Options) : IFieldSummary
{
    /// <summary>The draft of <paramref name="field" /> under <paramref name="id" />.</summary>
    public static TemplateFieldDraft From(long id, TemplateFieldForm field) => new(id, field.Name, field.Kind, CustomFieldOptionSummary.Unsaved(field.OptionNames));

    /// <summary>The answers that save the field.</summary>
    public TemplateFieldForm ToForm() => new() { Name = Name, Kind = Kind, OptionNames = Options.Select(option => option.Name).ToList() };
}
