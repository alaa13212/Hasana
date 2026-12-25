namespace Hasana.Application.Agents;

/// <summary>
///     What an agent changing the sections of a project asks: <c>Rename</c> comes first, then <c>Add</c>, the names of new sections that go one after another where <c>AddPlace</c> says, and then
///     <c>Move</c>, one move after another.
/// </summary>
public sealed record AgentSectionsChange(
    long ProjectId,
    IReadOnlyList<string>? Add = null,
    AgentSectionPlace? AddPlace = null,
    IReadOnlyList<AgentSectionRename>? Rename = null,
    IReadOnlyList<AgentSectionMove>? Move = null);
