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
    ///     Tells of the Milestone <paramref name="change" /> left past its date and holds the news of, within an open change holding it; nothing when it no longer
    ///     is late by that date, somebody was told, or another change still holds the same news.
    /// </summary>
    Task TellHeldAsync(LateNewsChangeBase change, CancellationToken cancellationToken);
}
