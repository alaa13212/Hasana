// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>An item an agent may pick by id, shown by its current name.</summary>
public sealed record AgentNamed(long Id, string Name);
