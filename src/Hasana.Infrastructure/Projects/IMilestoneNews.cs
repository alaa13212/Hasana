using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Projects;

/// <summary>Records the Milestones an open change reached, and tells of those it or time left past their date.</summary>
internal interface IMilestoneNews
{
    /// <summary>
    ///     Records in its project's activity each Milestone the open change completed, and tells once of each Milestone it holds that is open past a date nobody
    ///     was told of, all but the person whose change of its date, mark or status left it so. The news of a change that holds its notices stays with it, untold.
    /// </summary>
    Task NoteAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Tells once of each Milestone that <paramref name="held" /> left past its date and hold the news of, within an open change holding it; nothing of one that no longer
    ///     is late by that date, that somebody was told of, or of which a change beside them still holds the same news.
    /// </summary>
    Task TellHeldAsync(IReadOnlyList<LateNewsChangeBase> held, CancellationToken cancellationToken);
}
