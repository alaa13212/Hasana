namespace Hasana.Domain.Import;

/// <summary>Which of the loads of the Raw crawl into Hasana a load is.</summary>
public enum ImportLoadKind
{
    /// <summary>A few projects, imported to check the mapping and removable with everything they added.</summary>
    Trial,

    /// <summary>Every crawled project, imported once into a workspace with no tasks.</summary>
    Bulk,

    /// <summary>One crawled project not yet imported, brought in after the bulk import; what it adds stays.</summary>
    Project,
}
