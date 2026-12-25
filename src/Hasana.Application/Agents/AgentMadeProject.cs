// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

using Hasana.Application.ProjectTemplates;

namespace Hasana.Application.Agents;

/// <summary>A project an agent made, with its sections in order.</summary>
/// <param name="FromTemplate">What was left out of it or skipped; null for a project made without a template.</param>
public sealed record AgentMadeProject(long Id, IReadOnlyList<AgentNamed> Sections, ProjectFromTemplate? FromTemplate = null);
