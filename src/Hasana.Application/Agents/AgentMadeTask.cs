// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

using Hasana.Application.TaskTemplates;

namespace Hasana.Application.Agents;

/// <summary>A task an agent made.</summary>
/// <param name="FromTemplate">What was left out of it or did not go as planned; null for a task made without a template.</param>
public sealed record AgentMadeTask(long Id, TaskFromTemplate? FromTemplate = null);
