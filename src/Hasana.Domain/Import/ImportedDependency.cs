using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Import;

/// <summary>A dependency Asana holds of a task a running load brought in, kept until the load has brought in all its projects and makes or drops it.</summary>
[Index(nameof(LoadId), nameof(BlockingGid), nameof(BlockedGid), IsUnique = true)]
public sealed class ImportedDependency
{
    public long Id { get; set; }

    public long LoadId { get; set; }

    /// <summary>The Asana id of the project whose tasks showed the dependency.</summary>
    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string SourceGid { get; set; } = string.Empty;

    /// <summary>The name that project arrived with.</summary>
    [StringLength(DisplayName.MAX_LENGTH)] public string SourceName { get; set; } = string.Empty;

    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string BlockingGid { get; set; } = string.Empty;

    /// <summary>The name of the blocking task in Asana; null when Asana did not name it.</summary>
    [StringLength(TaskItem.MAX_NAME_LENGTH)] public string? BlockingName { get; set; }

    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string BlockedGid { get; set; } = string.Empty;

    /// <summary>The name of the blocked task in Asana; null when Asana did not name it.</summary>
    [StringLength(TaskItem.MAX_NAME_LENGTH)] public string? BlockedName { get; set; }

    /// <summary>The type Asana gave; null when it gave none.</summary>
    public DependencyType? Type { get; set; }

    public ImportLoad Load { get; set; } = null!;

    /// <summary>Takes the type and the names it lacks from <paramref name="other" />, the same dependency as Asana showed it at its other task; answers whether it took any.</summary>
    public bool FillFrom(ImportedDependency other)
    {
        bool isFilled = (Type is null && other.Type is not null) || (BlockingName is null && other.BlockingName is not null) || (BlockedName is null && other.BlockedName is not null);
        Type ??= other.Type;
        BlockingName ??= other.BlockingName;
        BlockedName ??= other.BlockedName;
        return isFilled;
    }
}
