namespace Hasana.Domain.Import;

/// <summary>What a stored item of the Raw crawl holds, in the order a crawl fetches them.</summary>
public enum RawItemKind
{
    Projects,

    Teams,

    Users,

    WorkspaceMemberships,

    CustomFields,

    Tags,

    Project,

    Sections,

    Tasks,

    Subtasks,

    Stories,

    Attachments,

    /// <summary>The content of an attached file.</summary>
    File,
}
