using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.HomePages;

/// <summary>A Widget on the Home page of a person who changed it.</summary>
[PrimaryKey(nameof(PersonId), nameof(Kind))]
public sealed class PlacedWidget
{
    public long PersonId { get; set; }

    public WidgetKind Kind { get; set; }

    /// <summary>Where the Widget stands on the page, counting from 1.</summary>
    public int Position { get; set; }

    public bool IsFullWidth { get; set; }

    /// <summary>The ids of the teams ticked for a Widget about teams; null while it follows the person's own.</summary>
    public List<long>? TeamIds { get; set; }

    [ForeignKey(nameof(PersonId))] public HomePage HomePage { get; set; } = null!;
}
