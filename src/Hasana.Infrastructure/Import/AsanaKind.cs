using System.Text.Json.Nodes;
using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>How the Raw crawl reads one kind of item: where Asana's API has it, how it is answered and where it lies in a zip.</summary>
internal sealed record AsanaKind(RawItemKind Kind, AsanaScope Scope, AsanaReading Reading, Func<string, string> Address)
{
    /// <summary>Where the item about an Asana id lies in a zip; null for a kind whose path names more than the id.</summary>
    public Func<string, string>? ZipPath { get; init; }

    /// <summary>What the records of a list of this kind, or its one record, show there is to read next.</summary>
    public Func<IEnumerable<JsonObject>, IEnumerable<FoundItem>> Find { get; init; } = _ => [];

    /// <summary>The file that the record Asana answers for an item of this kind names; null when it names none.</summary>
    public Func<JsonObject, AsanaFile?> NamedFile { get; init; } = _ => null;

    /// <summary>Whether what Asana answers shows it planned the project: dates of the project, a milestone or a status update.</summary>
    public Func<JsonNode, bool> HasPlan { get; init; } = _ => false;

    /// <summary>The kinds of item found through a list of this kind, which stay from an earlier crawl that read the list while Asana refuses it, but for the record of a portfolio that another list now gives.</summary>
    public IReadOnlyList<RawItemKind> KeptWithList { get; init; } = [];

    /// <summary>Whether the items that the stored copy of a list of this kind shows stay from an earlier crawl while Asana refuses the list.</summary>
    public bool IsKeptWithFound { get; init; }

    /// <summary>What the crawl does when Asana refuses or rejects the read.</summary>
    public WhenRefused WhenRefused { get; init; }

    /// <summary>The item of this kind about <paramref name="gid" />.</summary>
    public FoundItem ItemOf(string gid) => new(Kind, gid, ZipPath!(gid));
}

/// <summary>What the crawl does with a read Asana refuses or rejects.</summary>
internal enum WhenRefused
{
    /// <summary>Leaves a refused item out, counted as not shared, and tries a rejected read again.</summary>
    RetryRejected,

    /// <summary>Leaves the item out, counted as not shared.</summary>
    LeaveOut,

    /// <summary>Stores an empty list, not counted, when the plan does not offer the kind, and leaves the item out, counted as not shared, when its first page is refused or rejected.</summary>
    NoneOutsidePlan,
}

/// <summary>What an item of a kind is read about.</summary>
internal enum AsanaScope
{
    /// <summary>The workspace, once in every crawl.</summary>
    Workspace,

    /// <summary>Each project, in every crawl.</summary>
    Project,

    /// <summary>What another item showed there is.</summary>
    Found,
}

/// <summary>What Asana answers for an item.</summary>
internal enum AsanaReading
{
    Record,

    List,

    File,
}
