using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>One choice of a Dropdown custom field.</summary>
[Index(nameof(CustomFieldId), nameof(Position))]
public sealed class CustomFieldOption : IWorkRecord, IFieldOption
{
    public long Id { get; set; }

    public long CustomFieldId { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Where the option stands among its field's options, counting from 1.</summary>
    public int Position { get; set; }

    public CustomField CustomField { get; set; } = null!;
}
