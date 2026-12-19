using Hasana.Domain.Projects;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>
///     A project as an agent reads it. <c>Description</c> is the Overview text as Markdown, each Mention a link named as for a task;
///     <c>update_project</c> sends it back as the one it replaces. <c>Owner</c> is the Project owner, null for none.
/// </summary>
public sealed record AgentProject(long Id, string Name, string TeamName, ProjectVisibility Visibility, string Description, bool CanEdit, AgentNamed? Owner);
