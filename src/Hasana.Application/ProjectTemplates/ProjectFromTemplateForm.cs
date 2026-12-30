using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.ProjectTemplates;

/// <summary>What making a project from a project template asks.</summary>
public sealed class ProjectFromTemplateForm
{
    public long TemplateId { get; set; }

    [ValidDisplayName(Refusal.MissingProjectName)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The id of the team that owns the project; null until one is picked.</summary>
    [Chosen(Refusal.MissingTeam, Refusal.UnknownTeam)]
    public long? TeamId { get; set; }

    /// <summary>The id of the Project owner; null until one is picked.</summary>
    [Chosen(Refusal.MissingPerson, Refusal.UnknownPerson)]
    public long? OwnerId { get; set; }

    /// <summary>The start date of a Delivery project; null for none.</summary>
    public DateOnly? StartDate { get; set; }

    /// <summary>The Target finish of a Delivery project; null for none.</summary>
    public DateOnly? TargetFinish { get; set; }

    /// <summary>Who fills the template's roles; one that is not here, or names nobody, is skipped.</summary>
    public IReadOnlyList<TemplateRoleFill> Roles { get; set; } = [];
}
