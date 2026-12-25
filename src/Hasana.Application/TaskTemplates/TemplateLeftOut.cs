namespace Hasana.Application.TaskTemplates;

/// <summary>What was left out of a task made from a Task template, or of a template copied or made from a task, each part by the names of its items.</summary>
public sealed record TemplateLeftOut
{
    /// <summary>Nothing left out.</summary>
    public static readonly TemplateLeftOut NONE = new()
    {
        Projects = [],
        PrivateProjectCount = 0,
        Followers = [],
        Fields = [],
        Tags = [],
        Files = [],
        Milestones = [],
    };

    /// <summary>The other projects the caller may read and not add tasks to.</summary>
    public required IReadOnlyList<string> Projects { get; init; }

    /// <summary>How many other projects the caller may not read were left out.</summary>
    public required int PrivateProjectCount { get; init; }

    /// <summary>The Followers who are deactivated or may not read the project.</summary>
    public required IReadOnlyList<string> Followers { get; init; }

    /// <summary>The custom fields that no project of the task lists, or lists without the chosen option.</summary>
    public required IReadOnlyList<string> Fields { get; init; }

    /// <summary>The tags that no project of the task lists.</summary>
    public required IReadOnlyList<string> Tags { get; init; }

    /// <summary>The files still being scanned or blocked.</summary>
    public required IReadOnlyList<string> Files { get; init; }

    /// <summary>The Milestones that became ordinary tasks in a Backlog.</summary>
    public required IReadOnlyList<string> Milestones { get; init; }

    /// <summary>Whether nothing was left out.</summary>
    public bool IsNothing => PrivateProjectCount == 0 && new[] { Projects, Followers, Fields, Tags, Files, Milestones }.All(names => names.Count == 0);
}
