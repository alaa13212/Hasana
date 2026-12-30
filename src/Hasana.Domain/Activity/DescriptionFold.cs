using Hasana.Domain.People;

namespace Hasana.Domain.Activity;

/// <summary>What a description edit does to the latest description change of a task, project, goal or template.</summary>
public enum DescriptionFold
{
    /// <summary>The edit starts an entry of its own.</summary>
    Separate,

    /// <summary>The edit moved the latest entry's end.</summary>
    Extended,

    /// <summary>The edit went back to the latest entry's start, so the entry is to be removed.</summary>
    Cancelled,
}

/// <summary>The rule that merges description edits made close together into one entry, for tasks, projects, goals and templates alike.</summary>
public static class DescriptionFolds
{
    private static readonly TimeSpan WINDOW = TimeSpan.FromMinutes(5);

    /// <summary>
    ///     Folds <paramref name="edit" /> into <paramref name="latest" /> when the same Actor made it within five minutes of that entry's
    ///     first save, starting where it ended; an edit back to the entry's start cancels it.
    /// </summary>
    public static DescriptionFold Apply(IDescriptionEntry? latest, DescriptionEditBy edit)
    {
        if (latest?.DescriptionRevision is not { } revision || !Continues(latest, edit))
            return DescriptionFold.Separate;

        if (edit.After == revision.Before)
            return DescriptionFold.Cancelled;

        revision.After = edit.After;
        revision.Version = edit.Version;
        return DescriptionFold.Extended;
    }

    private static bool Continues(IDescriptionEntry latest, DescriptionEditBy edit) =>
        new Maker(latest.ActorKind, latest.ActorId) == edit.By && edit.At - latest.At <= WINDOW && latest.DescriptionRevision!.After == edit.Before;
}
