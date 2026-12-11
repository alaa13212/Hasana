using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>A named value every task of the workspace may carry, such as Story points.</summary>
[Index(nameof(Name), IsUnique = true)]
public sealed class CustomField
{
    public const int MAX_TEXT_LENGTH = 2000;

    public long Id { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    public CustomFieldKind Kind { get; set; }

    /// <summary>The options of a Dropdown field, in the order they are offered; empty for the other kinds.</summary>
    public List<CustomFieldOption> Options { get; set; } = new();
}
