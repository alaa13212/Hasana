namespace Hasana.Application.Agents;

/// <summary>Where an agent's list shows a task: the project whose page shows it and the section it sits in there, each null for none.</summary>
public sealed record AgentTaskListing(string? Project, string? Section)
{
    /// <summary>Listed under no project or section.</summary>
    public static readonly AgentTaskListing NONE = new(Project: null, Section: null);
}
