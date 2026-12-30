using Hasana.Application.Search;
using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Triage;

/// <summary>
///     Triages Intake items from a list or an open task: an item leaves the list that shows it at once and comes back there when the change is refused or undone. An item no
///     list shows is only sent, and a refusal is then the caller's to show.
/// </summary>
public interface ITriage
{
    /// <summary>Has <paramref name="list" />, in place of any other, show what is triaged from now on.</summary>
    void Follow(ITriageList list);

    /// <summary>Has <paramref name="list" /> show nothing of it any more.</summary>
    void Leave(ITriageList list);

    /// <summary>The reason last given for declining the item with <paramref name="taskId" />, until the server accepts it; empty for none.</summary>
    string ReasonFor(long taskId);

    /// <summary>Accepts <paramref name="task" /> for the person <paramref name="form" /> names, offering to undo it.</summary>
    Task AcceptAsync(TriagedTask task, AssignTaskForm form);

    /// <summary>Assigns <paramref name="task" /> to the caller with <paramref name="personId" />, who claims it and is told so, with nothing to undo it.</summary>
    Task ClaimAsync(TriagedTask task, long? personId);

    /// <summary>Moves <paramref name="task" /> to the Intake of the team with <paramref name="teamId" />, offering to undo it.</summary>
    Task ForwardAsync(TriagedTask task, long teamId);

    /// <summary>Merges <paramref name="task" /> into <paramref name="original" />, offering to undo it.</summary>
    Task MergeAsync(TriagedTask task, SearchSuggestion original);

    /// <summary>Declines <paramref name="task" /> for <paramref name="reason" />, offering to undo it.</summary>
    Task DeclineAsync(TriagedTask task, string reason);
}
