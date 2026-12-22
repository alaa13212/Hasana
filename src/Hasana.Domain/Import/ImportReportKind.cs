namespace Hasana.Domain.Import;

/// <summary>What an entry of the Import report says did not arrive as Asana held it.</summary>
public enum ImportReportKind
{
    /// <summary>A Backlog dropped the start date Asana gave the project.</summary>
    StartDateDropped,

    /// <summary>A Backlog dropped the due date Asana gave the project.</summary>
    TargetFinishDropped,

    /// <summary>A Backlog dropped the project's completion in Asana and arrived archived.</summary>
    CompletionDropped,

    /// <summary>The project has no Project owner: its owner in Asana is no active person who works on the owning team's projects.</summary>
    OwnerDropped,

    /// <summary>A status update of the project was dropped: the project is a Backlog, or Asana gave the update no status Hasana has.</summary>
    StatusUpdateDropped,

    /// <summary>A milestone arrived in a Backlog as an ordinary task, its date as the Due date.</summary>
    MilestoneMadeTask,

    /// <summary>A status update arrived with its title or a text part cut to the length Hasana keeps.</summary>
    StatusUpdateShortened,

    /// <summary>Someone Asana named as the author of status updates of the project but no longer lists among its users, so they show as by a Former Asana user.</summary>
    StatusUpdateAuthorDropped,

    /// <summary>The load brought in status updates without the comments they may have in Asana, which are not crawled; it has one such entry, about no project.</summary>
    StatusUpdateCommentsLeftOut,
}
