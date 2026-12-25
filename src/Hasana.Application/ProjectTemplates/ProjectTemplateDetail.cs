using Hasana.Application.Changes;
using Hasana.Application.Filtering;
using Hasana.Application.Portfolios;
using Hasana.Application.RichText;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Visibility;

namespace Hasana.Application.ProjectTemplates;

/// <summary>A project template with everything it holds.</summary>
public sealed record ProjectTemplateDetail : IDescribedItem
{
    public required long Id { get; init; }

    /// <summary>The version a change of the template names.</summary>
    public required int Version { get; init; }

    public required string Name { get; init; }

    public required ProjectKind Kind { get; init; }

    /// <summary>Who may use the template.</summary>
    public required ItemVisibility Visibility { get; init; }

    public required long TeamId { get; init; }

    public required string TeamName { get; init; }

    /// <summary>The Visibility of the projects made from the template.</summary>
    public required ItemVisibility ProjectVisibility { get; init; }

    /// <summary>The Project description as Markdown, as it is edited.</summary>
    public required string Description { get; init; }

    public required string DescriptionHtml { get; init; }

    /// <summary>Which writing of the Project description it is.</summary>
    public int DescriptionVersion { get; init; }

    public required ShiftMode ShiftMode { get; init; }

    public required StatusCadence StatusCadence { get; init; }

    public required IReadOnlyList<TemplateSectionAnswer> Sections { get; init; }

    /// <summary>The Template roles whoever makes a project fills, in order.</summary>
    public IReadOnlyList<TemplateRoleAnswer> Roles { get; init; } = [];

    public required IReadOnlyList<TemplateFieldForm> Fields { get; init; }

    public required IReadOnlyList<TagSummary> Tags { get; init; }

    /// <summary>The Forms a view may name, in order.</summary>
    public IReadOnlyList<FilterChoice> Forms { get; init; } = [];

    /// <summary>The Named views, the default first and the others by name.</summary>
    public required IReadOnlyList<TemplateViewForm> Views { get; init; }

    public required IReadOnlyList<TemplateMemberSummary> Members { get; init; }

    /// <summary>The portfolios to join that the caller may read.</summary>
    public required IReadOnlyList<PortfolioSummary> Portfolios { get; init; }

    /// <summary>How many of the portfolios to join the caller may not read.</summary>
    public required int PrivatePortfolioCount { get; init; }

    /// <summary>Whether the caller may change and delete the template.</summary>
    public required bool CanChange { get; init; }

    /// <summary>Who changed the template last; null for a caller who may not change it.</summary>
    public required LastChange? LastChange { get; init; }

    /// <summary>The detail of <paramref name="template" />, whose team, sections, roles, fields, Forms, maker and last changer are loaded.</summary>
    public static ProjectTemplateDetail From(ProjectTemplate template, ProjectTemplateReadout readout) => new()
    {
        Id = template.Id,
        Version = template.Version,
        Name = template.Name,
        Kind = template.Kind,
        Visibility = template.Visibility,
        TeamId = template.TeamId,
        TeamName = template.Team.Name,
        ProjectVisibility = template.ProjectVisibility,
        Description = readout.Description,
        DescriptionHtml = readout.DescriptionHtml,
        DescriptionVersion = template.DescriptionVersion,
        ShiftMode = template.ShiftMode,
        StatusCadence = template.StatusCadence,
        Sections = template.Sections.OrderBy(section => section.Position).Select(TemplateSectionAnswer.From).ToList(),
        Roles = template.Roles.OrderBy(role => role.Position).Select(TemplateRoleAnswer.From).ToList(),
        Fields = template.Fields.OrderBy(field => field.Position).Select(TemplateFieldForm.From).ToList(),
        Tags = readout.Tags,
        Forms = FilterChoice.FormsOf(template),
        Views = readout.Views,
        Members = readout.Members,
        Portfolios = readout.Portfolios,
        PrivatePortfolioCount = readout.PrivatePortfolioCount,
        CanChange = readout.CanChange,
        LastChange = readout.CanChange ? LastChange.From(template) : null,
    };
}
