namespace Hasana.Application.TaskTemplates;

/// <summary>What was left out of a task made from a Task template, or of a template copied or made from a task, each part by the names of its items.</summary>
public sealed record TemplateLeftOut
{
    /// <summary>Nothing left out.</summary>
    public static readonly TemplateLeftOut NONE = new();

    /// <summary>The other projects the caller may read and not add tasks to.</summary>
    public IReadOnlyList<string> Projects { get; init; } = [];

    /// <summary>How many other projects the caller may not read were left out.</summary>
    public int PrivateProjectCount { get; init; }

    /// <summary>The Followers who are deactivated or may not read the project.</summary>
    public IReadOnlyList<string> Followers { get; init; } = [];

    /// <summary>The custom fields that no project of the task lists, or lists without the chosen option.</summary>
    public IReadOnlyList<string> Fields { get; init; } = [];

    /// <summary>The tags that no project of the task lists.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>The files still being scanned or blocked.</summary>
    public IReadOnlyList<string> Files { get; init; } = [];

    /// <summary>The Milestones that became ordinary tasks in a Backlog.</summary>
    public IReadOnlyList<string> Milestones { get; init; } = [];

    /// <summary>Whether nothing was left out.</summary>
    public bool IsNothing => PrivateProjectCount == 0 && new[] { Projects, Followers, Fields, Tags, Files, Milestones }.All(names => names.Count == 0);

    /// <summary>The items <paramref name="readout" /> gathered.</summary>
    public static TemplateLeftOut From(TemplateLeftOutReadout readout) => new()
    {
        Projects = readout.Projects,
        PrivateProjectCount = readout.PrivateProjectCount,
        Followers = readout.Followers,
        Fields = readout.Fields,
        Tags = readout.Tags,
        Files = readout.Files,
        Milestones = readout.Milestones,
    };
}

/// <summary>The names of the items gathered while a template was used or copied, by part, and how many projects had none to show.</summary>
public readonly record struct TemplateLeftOutReadout(
    IReadOnlyList<string> Projects,
    int PrivateProjectCount,
    IReadOnlyList<string> Followers,
    IReadOnlyList<string> Fields,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> Files,
    IReadOnlyList<string> Milestones);
