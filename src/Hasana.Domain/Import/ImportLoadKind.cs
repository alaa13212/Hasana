namespace Hasana.Domain.Import;

/// <summary>Which of the loads of the Raw crawl into Hasana a load is.</summary>
public enum ImportLoadKind
{
    /// <summary>A few projects, with the portfolios holding them and the goals those are connected to, imported to check the mapping and removable with everything they added.</summary>
    Trial,

    /// <summary>Every crawled project, portfolio and goal, imported once into a workspace with no tasks.</summary>
    Bulk,

    /// <summary>One crawled project not yet imported, brought in after the bulk import with no portfolio and no goal; what it adds stays.</summary>
    Project,
}
