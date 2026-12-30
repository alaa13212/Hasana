using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Import;

/// <summary>One item of the Raw crawl: a list or record as Asana answered it, an attached file or a user's photo; waiting to be fetched or stored.</summary>
[Index(nameof(Round), nameof(IsFetched), nameof(Kind))]
[Index(nameof(Gid))]
[Index(nameof(StorageKey))]
[Index(nameof(PendingKey))]
public sealed class RawItem
{
    /// <summary>The longest path an item has in a downloaded zip.</summary>
    public const int MAX_PATH_LENGTH = 400;

    /// <summary>The length of a <see cref="StorageKey" />.</summary>
    public const int STORAGE_KEY_LENGTH = 38;

    public long Id { get; set; }

    /// <summary>The id of the project the item belongs to; null for data every project uses.</summary>
    public long? ProjectId { get; set; }

    public RawItemKind Kind { get; set; }

    /// <summary>The Asana id of what the item is about: the task, attachment, user or project; empty for a list of the workspace.</summary>
    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string Gid { get; set; } = string.Empty;

    /// <summary>Where the item lies in a downloaded zip.</summary>
    [StringLength(MAX_PATH_LENGTH)] public string Path { get; set; } = string.Empty;

    /// <summary>The key the content is stored under.</summary>
    [StringLength(STORAGE_KEY_LENGTH)] public string StorageKey { get; set; } = string.Empty;

    /// <summary>Whether content is stored under <see cref="StorageKey" />.</summary>
    public bool IsStored { get; set; }

    /// <summary>The hash of what tells the stored content of a photo from another photo of the same user; null for any other kind.</summary>
    [StringLength(TokenHashes.LENGTH)] public string? Version { get; set; }

    /// <summary>Whether the stored content shows Asana planned the project: dates of the project, a milestone or a status update.</summary>
    public bool HasPlan { get; set; }

    /// <summary>The key the content being fetched is stored under until the fetch is recorded; null when none is.</summary>
    [StringLength(STORAGE_KEY_LENGTH)] public string? PendingKey { get; set; }

    /// <summary>The offset of the page a list read so far goes on at, the earlier pages stored under <see cref="PendingKey" />.</summary>
    public string? NextPage { get; set; }

    /// <summary>Whether the latest try left the item out, which Asana did not share or Hasana did not download.</summary>
    public bool IsRefused { get; set; }

    /// <summary>The latest round that came across the item, itself or in the stored copy of a list Asana refused it.</summary>
    public int Round { get; set; }

    /// <summary>Whether <see cref="Round" /> has done with the item.</summary>
    public bool IsFetched { get; set; }

    public AsanaProject? Project { get; set; }
}
