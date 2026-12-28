using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Import;

/// <summary>A project of the picked Asana workspace.</summary>
[Index(nameof(Gid), IsUnique = true)]
public sealed class AsanaProject
{
    public long Id { get; set; }

    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string Gid { get; set; } = string.Empty;

    [StringLength(AsanaImport.MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    public bool IsArchived { get; set; }

    /// <summary>Whether a workspace admin unticked it.</summary>
    public bool IsExcluded { get; set; }

    /// <summary>Whether Asana would not show it to the token in the latest crawl.</summary>
    public bool IsUnavailable { get; set; }

    /// <summary>The Asana id of the project template it was made from, as the latest crawl read it; null for none.</summary>
    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string? TemplateGid { get; set; }

    public List<RawItem> Items { get; set; } = new();

    /// <summary>The project's row of the mapping; null until a crawl that took the project finishes.</summary>
    public ProjectMapping? Mapping { get; set; }
}
