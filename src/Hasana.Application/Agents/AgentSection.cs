// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A section among a task's subtasks, with its subtasks in order; no id and name for the subtasks in no section.</summary>
public sealed record AgentSection(long? Id, string? Name, IReadOnlyList<AgentTaskRow> Tasks);
