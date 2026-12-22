using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Import;

/// <summary>A project or a portfolio that a portfolio of the picked Asana workspace lists, whether or not the crawl read it.</summary>
[PrimaryKey(nameof(PortfolioId), nameof(Gid))]
[Index(nameof(Gid))]
public sealed class AsanaPortfolioItem
{
    /// <summary>The id of the crawled portfolio that lists the item.</summary>
    public long PortfolioId { get; set; }

    /// <summary>The Asana id of the project or portfolio listed.</summary>
    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string Gid { get; set; } = string.Empty;

    public AsanaPortfolio Portfolio { get; set; } = null!;
}
