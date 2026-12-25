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
    long TeamId,
    string Name,
    ProjectKind? Kind = null,
    string? Description = null,
    long? OwnerId = null,
    DateOnly? StartDate = null,
    DateOnly? TargetFinish = null,
    ItemVisibility? Visibility = null,
    IReadOnlyList<string>? Sections = null,
    long? TemplateId = null,
    IReadOnlyList<TemplateRoleFill>? Roles = null)
{
    /// <summary>Whether it asks for something a project template sets.</summary>
    [JsonIgnore]
    public bool HasPartOfTemplate => Kind is not null || !string.IsNullOrWhiteSpace(Description) || Visibility is not null || Sections is { Count: > 0 };
}
