using System.ComponentModel;

namespace Hasana.Application.Agents;

/// <summary>
///     What an agent changing the sections of a project asks: <c>Rename</c> comes first, then <c>Add</c>, the names of new sections that go one after another where <c>AddPlace</c> says, and then
///     <c>Move</c>, one move after another.
/// </summary>
public sealed record AgentSectionsChange(
    [property: Description("The project whose sections change.")]
    long ProjectId,
    [property: Description("The names of new sections, one after another.")]
    IReadOnlyList<string>? Add = null,
    [property: Description("Where the new sections go; last when left out.")]
    AgentSectionPlace? AddPlace = null,
    [property: Description("Sections to give new names.")]
    IReadOnlyList<AgentSectionRename>? Rename = null,
    [property: Description("Sections to move, one after another.")]
    IReadOnlyList<AgentSectionMove>? Move = null);
