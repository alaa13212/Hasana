using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A short label any task of the workspace may carry.</summary>
[Index(nameof(Name), IsUnique = true)]
public sealed class Tag
{
    public long Id { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;
}
