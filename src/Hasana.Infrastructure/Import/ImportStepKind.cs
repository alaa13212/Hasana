namespace Hasana.Infrastructure.Import;

/// <summary>What a step of a load does, in the order a load does them.</summary>
internal enum ImportStepKind
{
    /// <summary>Brings in a crawled project.</summary>
    Project,

    /// <summary>Settles the milestones, makes the dependencies and lists the Task templates across the projects, and reports the project templates.</summary>
    Join,

    /// <summary>Brings in a crawled portfolio.</summary>
    Portfolio,

    /// <summary>Brings in a crawled goal.</summary>
    Goal,

    /// <summary>Writes the links to Asana tasks and projects as Mentions and ends the load.</summary>
    Link,
}
