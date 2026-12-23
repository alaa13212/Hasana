namespace Hasana.Application.Agents;

/// <summary>Where an agent's list shows a task: the project whose page shows it, the section it sits in there, or in My Tasks, and the part of My Tasks it sits in, each null for none.</summary>
public sealed record AgentTaskPlaceReadout(string? Project, string? Section, AgentMyTasksPart? Part)
{
    private const string RECENTLY_ASSIGNED = "Recently assigned";

    /// <summary>Listed under no project, section or part.</summary>
    public static readonly AgentTaskPlaceReadout NONE = new(Project: null, Section: null, Part: null);

    /// <summary>Listed on the page of <paramref name="project" />, in <paramref name="section" /> or in none.</summary>
    public static AgentTaskPlaceReadout OnPage(string project, string? section) => new(project, section, Part: null);

    /// <summary>Listed in <paramref name="part" /> of My Tasks, in the person's own <paramref name="section" /> or, for null, in Recently assigned.</summary>
    public static AgentTaskPlaceReadout InPart(AgentMyTasksPart part, string? section) => new(Project: null, section ?? RECENTLY_ASSIGNED, part);
}
