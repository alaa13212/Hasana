// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

using Hasana.Application.Search;

namespace Hasana.Application.Agents;

/// <summary>An open Form as an agent's search finds it, with the team that owns its project and nothing of the project itself.</summary>
public sealed record AgentForm(long Id, string Name, string TeamName)
{
    /// <summary>The row for <paramref name="result" />.</summary>
    public static AgentForm From(FormResult result) => new(result.Id, result.Name, result.TeamName);
}
