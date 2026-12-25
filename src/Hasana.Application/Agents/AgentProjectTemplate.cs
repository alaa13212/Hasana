// ReSharper disable UnusedAutoPropertyAccessor.Global -- an agent reads these answer fields, not this code.

using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Rules;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using TemplateFieldForm = Hasana.Application.ProjectTemplates.TemplateFieldForm;

namespace Hasana.Application.Agents;

/// <summary>A project template as an agent reads it, with everything a project made from it gets.</summary>
public sealed record AgentProjectTemplate
{
    public required long Id { get; init; }

    public required string Name { get; init; }

    public required ProjectKind Kind { get; init; }

    /// <summary>Who may use the template.</summary>
    public required ItemVisibility Visibility { get; init; }

    /// <summary>The team that owns the template.</summary>
    public required AgentNamed Team { get; init; }

    /// <summary>The Visibility of the projects made from the template.</summary>
    public required ItemVisibility ProjectVisibility { get; init; }

    /// <summary>The Project description as Markdown.</summary>
    public required string Description { get; init; }

    public required ShiftMode ShiftMode { get; init; }

    /// <summary>How often a Delivery project owes a Status update; null for a Backlog.</summary>
    public required StatusCadence? StatusCadence { get; init; }

    public required IReadOnlyList<TemplateSectionAnswer> Sections { get; init; }

    /// <summary>The Template roles a project made from the template fills or skips, by whose id <c>create_project</c> names who fills one.</summary>
    public required IReadOnlyList<TemplateRoleAnswer> Roles { get; init; }

    public required IReadOnlyList<TemplateFieldForm> Fields { get; init; }

    public required IReadOnlyList<AgentNamed> Tags { get; init; }

    public required IReadOnlyList<TemplateViewForm> Views { get; init; }

    public required IReadOnlyList<TemplateMemberSummary> Members { get; init; }

    /// <summary>The portfolios to join that the agent's person may read.</summary>
    public required IReadOnlyList<PortfolioSummary> Portfolios { get; init; }

    /// <summary>How many of the portfolios to join the agent's person may not read.</summary>
    public required int PrivatePortfolioCount { get; init; }

    public required ProjectReviewRules ReviewRules { get; init; }

    public required IReadOnlyList<TemplateFormSummary> Forms { get; init; }

    public required ProjectRules Rules { get; init; }

    public required IReadOnlyList<TaskTemplateSummary> TaskTemplates { get; init; }

    /// <summary>The template <paramref name="detail" /> shows, with what <paramref name="readout" /> read beside it.</summary>
    public static AgentProjectTemplate From(ProjectTemplateDetail detail, AgentProjectTemplateReadout readout) => new()
    {
        Id = detail.Id,
        Name = detail.Name,
        Kind = detail.Kind,
        Visibility = detail.Visibility,
        Team = new AgentNamed(detail.TeamId, detail.TeamName),
        ProjectVisibility = detail.ProjectVisibility,
        Description = readout.Description,
        ShiftMode = detail.ShiftMode,
        StatusCadence = detail.Kind == ProjectKind.Delivery ? detail.StatusCadence : null,
        Sections = detail.Sections,
        Roles = detail.Roles,
        Fields = detail.Fields,
        Tags = detail.Tags.Select(tag => new AgentNamed(tag.Id, tag.Name)).ToList(),
        Views = detail.Views,
        Members = detail.Members,
        Portfolios = detail.Portfolios,
        PrivatePortfolioCount = detail.PrivatePortfolioCount,
        ReviewRules = readout.ReviewRules,
        Forms = readout.Parts.Forms,
        Rules = readout.Parts.Rules,
        TaskTemplates = readout.Parts.TaskTemplates,
    };
}
