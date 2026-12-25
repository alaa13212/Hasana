using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;

namespace Hasana.Application.ProjectTemplates;

/// <summary>What saving a project template asks: everything it holds but its description, and the version the caller changed.</summary>
public sealed class ProjectTemplateForm : ICompositeForm
{
    public long TemplateId { get; set; }

    /// <summary>The version of the template the answers replace.</summary>
    public int Version { get; set; }

    [ValidDisplayName(Refusal.MissingProjectTemplateName)]
    public string Name { get; set; } = string.Empty;

    /// <summary>Who may use the template.</summary>
    [DefinedValue(Refusal.UnknownVisibility)]
    public ItemVisibility Visibility { get; set; }

    /// <summary>The Visibility of the projects made from the template.</summary>
    [DefinedValue(Refusal.UnknownVisibility)]
    public ItemVisibility ProjectVisibility { get; set; }

    [DefinedValue(Refusal.UnknownShiftMode)]
    public ShiftMode ShiftMode { get; set; }

    /// <summary>The Status cadence, which a template for a Backlog holds and nothing uses.</summary>
    [DefinedValue(Refusal.UnknownStatusCadence, Except = StatusCadence.Quarterly)]
    public StatusCadence StatusCadence { get; set; }

    /// <summary>The sections, in order; one the template has that is missing here goes.</summary>
    [ValidDisplayNames(Refusal.MissingSectionName)]
    public IReadOnlyList<TemplateSectionAnswer> Sections { get; set; } = [];

    /// <summary>The Template roles, in order; one the template has that is missing here goes, and whatever names it names nobody.</summary>
    [ValidDisplayNames(Refusal.MissingTemplateRole)]
    [MaxNameLength(Refusal.ProjectRoleTooLong, ProjectRole.MAX_LABEL_LENGTH)]
    [DistinctNames(Refusal.DuplicateTemplateRole)]
    public IReadOnlyList<TemplateRoleAnswer> Roles { get; set; } = [];

    /// <summary>The Custom fields, in the order they are offered; one the template has that is missing here goes.</summary>
    [DistinctNames(Refusal.DuplicateFieldName)]
    public IReadOnlyList<TemplateFieldForm> Fields { get; set; } = [];

    [ValidDisplayNames(Refusal.MissingTagName)]
    [DistinctNames(Refusal.DuplicateTagName)]
    public IReadOnlyList<TemplateTagAnswer> Tags { get; set; } = [];

    /// <summary>The Named views, at most one of them the default.</summary>
    [DistinctNames(Refusal.ViewNameTaken)]
    public IReadOnlyList<TemplateViewForm> Views { get; set; } = [];

    /// <summary>The ids of the people who become Project members.</summary>
    public IReadOnlyList<long> MemberIds { get; set; } = [];

    /// <summary>The ids of the portfolios to join that the caller may read; those of the template they may not read stay.</summary>
    public IReadOnlyList<long> PortfolioIds { get; set; } = [];

    /// <summary>The ids of the members the template had when the caller read it: one the save names who can no longer be added is left out rather than refused.</summary>
    public IReadOnlyList<long> ReadMemberIds { get; set; } = [];

    /// <summary>The ids of the portfolios to join that the caller read in the template: one the save names that they can no longer add is left out rather than refused.</summary>
    public IReadOnlyList<long> ReadPortfolioIds { get; set; } = [];

    public IEnumerable<object> Parts => [.. Fields, .. Views, .. Views.Select(view => view.Settings)];

    /// <summary>The answers that keep <paramref name="template" /> as it is.</summary>
    public static ProjectTemplateForm From(ProjectTemplateDetail template)
    {
        List<long> memberIds = template.Members.Select(member => member.PersonId).ToList();
        List<long> portfolioIds = template.Portfolios.Select(portfolio => portfolio.Id).ToList();
        return new ProjectTemplateForm
        {
            TemplateId = template.Id,
            Version = template.Version,
            Name = template.Name,
            Visibility = template.Visibility,
            ProjectVisibility = template.ProjectVisibility,
            ShiftMode = template.ShiftMode,
            StatusCadence = template.StatusCadence,
            Sections = template.Sections,
            Roles = template.Roles,
            Fields = template.Fields,
            Tags = template.Tags.Select(tag => new TemplateTagAnswer(tag.Id, tag.Name)).ToList(),
            Views = template.Views,
            MemberIds = memberIds,
            ReadMemberIds = memberIds,
            PortfolioIds = portfolioIds,
            ReadPortfolioIds = portfolioIds,
        };
    }
}
