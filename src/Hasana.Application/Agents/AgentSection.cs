// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A section among a task's subtasks, with those of its subtasks that are on the page, in order, and how many it has in all; no id and name for the subtasks in no section.</summary>
public sealed record AgentSection(long? Id, string? Name, IReadOnlyList<AgentTaskRow> Tasks, int Total);
