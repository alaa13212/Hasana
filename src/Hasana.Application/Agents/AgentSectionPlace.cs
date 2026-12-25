namespace Hasana.Application.Agents;

/// <summary>Where an agent puts a section among the others of its project: last unless <c>AfterSectionId</c> or <c>IsAtStart</c> says.</summary>
/// <param name="AfterSectionId">The section it goes after.</param>
/// <param name="IsAtStart">Whether it goes first, when no section is named.</param>
public sealed record AgentSectionPlace(long? AfterSectionId = null, bool IsAtStart = false);
