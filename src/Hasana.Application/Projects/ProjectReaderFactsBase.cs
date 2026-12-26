using Hasana.Application.Sections;
using Hasana.Application.Tasks;

namespace Hasana.Application.Projects;

/// <summary>What a view of a project tells its reader beside the tasks it shows: what they may do there, the subtasks to expand, the names of parents, how far each section is and which the reader folded.</summary>
public abstract record ProjectReaderFactsBase
{
    /// <summary>Whether the caller may add a task of their own: they work on the owning team's projects and may assign themselves there; false except for a Calendar view.</summary>
    public bool CanAddOwn { get; init; }

    /// <summary>What the caller may do to the dates of the open tasks of the project shown, expanded subtasks among them; empty unless the query asks.</summary>
    public IReadOnlyList<TaskDateRights> DateRights { get; init; } = [];

    /// <summary>The tasks shown that have subtasks to expand, with the subtasks of those expanded; empty unless the query asks.</summary>
    public IReadOnlyList<ParentTask> Parents { get; init; } = [];

    /// <summary>By the id of each task the project lists that is a subtask, the name of its parent; one whose parent the caller may not read is left out, and all are unless the query asks.</summary>
    public IReadOnlyDictionary<long, string> ParentNames { get; init; } = new Dictionary<long, string>();

    /// <summary>How far each named section is, in the project's order.</summary>
    public IReadOnlyList<SectionProgress> Progress { get; init; } = [];

    /// <summary>The ids of the sections the caller keeps folded in the List.</summary>
    public IReadOnlyList<long> FoldedSectionIds { get; init; } = [];
}
