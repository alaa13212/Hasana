using Hasana.Application.TaskTemplates;

namespace Hasana.Application.Agents;

/// <summary>What an agent reads of a task of a Task template besides its view: the description as an agent reads it, and what the project template of the template has, null for a template of a project.</summary>
public readonly record struct AgentTemplateTaskReadout(string Description, TemplateOwnLists? Own);
