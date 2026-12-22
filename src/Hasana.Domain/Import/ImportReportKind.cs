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

    /// <summary>A Backlog dropped a status update of the project.</summary>
    StatusUpdateDropped,

    /// <summary>A milestone arrived in a Backlog as an ordinary task, its date as the Due date.</summary>
    MilestoneMadeTask,
}
