// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A project a task lives in and its section there, null for none.</summary>
public sealed record AgentHome(long ProjectId, string ProjectName, long? SectionId, string? SectionName);
