using System.ComponentModel;
using System.Text.Json.Serialization;
using Hasana.Application.ProjectTemplates;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Agents;

/// <summary>
///     What an agent creating a project asks; what is left out starts as for a person, the Project owner being the agent's person. With <c>TemplateId</c> the project is made from that project template,
///     which sets its <c>Kind</c>, <c>Description</c>, <c>Visibility</c> and <c>Sections</c>, and <c>Roles</c> says who fills its Template roles.
/// </summary>
public sealed record NewAgentProject(
    [property: Description("The team that owns the project.")]
    long TeamId,
    [property: Description("What the project is called.")]
    string Name,
    [property: Description("Delivery when left out.")]
    ProjectKind? Kind = null,
    [property: Description("The Overview text as Markdown.")]
    string? Description = null,
    [property: Description("The Project owner; the person you act for when left out.")]
    long? OwnerId = null,
    [property: Description("A Delivery project's start date.")]
    DateOnly? StartDate = null,
    [property: Description("A Delivery project's Target finish.")]
    DateOnly? TargetFinish = null,
    [property: Description("Who may read it.")]
    ItemVisibility? Visibility = null,
    [property: Description("The names of its first sections in order, at most 100.")]
    IReadOnlyList<string>? Sections = null,
    [property: Description("The project template to make it from.")]
    long? TemplateId = null,
    [property: Description("Who fills each Template role: a personId or a teamId.")]
    IReadOnlyList<TemplateRoleFill>? Roles = null)
{
    /// <summary>Whether it asks for something a project template sets.</summary>
    [JsonIgnore]
    public bool HasPartOfTemplate => Kind is not null || !string.IsNullOrWhiteSpace(Description) || Visibility is not null || Sections is { Count: > 0 };
}
