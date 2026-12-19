using System.Text.Json.Nodes;
using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>How the Raw crawl reads one kind of item: where Asana's API has it, how it is answered and where it lies in a zip.</summary>
internal sealed record AsanaKind(RawItemKind Kind, AsanaScope Scope, AsanaReading Reading, Func<string, string> Address)
{
    /// <summary>Where the item about an Asana id lies in a zip; null for a kind whose path names more than the id.</summary>
    public Func<string, string>? ZipPath { get; init; }

    /// <summary>What a list of this kind shows there is to read next.</summary>
    public Func<IEnumerable<JsonObject>, IEnumerable<FoundItem>> Find { get; init; } = _ => [];

    /// <summary>Whether Asana rejecting the read means it has nothing of this kind.</summary>
    public bool IsOptional { get; init; }

    /// <summary>Whether Asana refusing or rejecting the list, as a plan without it may, means there is none.</summary>
    public bool IsNoneWhenRefused { get; init; }

    /// <summary>The item of this kind about <paramref name="gid" />.</summary>
    public FoundItem ItemOf(string gid) => new(Kind, gid, ZipPath!(gid));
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
