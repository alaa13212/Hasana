namespace Hasana.Infrastructure.Projects;

/// <summary>Records the Milestones an open change reached, and tells of those it or time left past their date.</summary>
internal interface IMilestoneNews
{
    /// <summary>
    ///     Records in its project's activity each Milestone the open change completed, and tells once of each Milestone it holds that is open past a date nobody
    ///     was told of, all but the person whose change of its date, mark or status left it so.
    /// </summary>
    Task NoteAsync(CancellationToken cancellationToken);
}
