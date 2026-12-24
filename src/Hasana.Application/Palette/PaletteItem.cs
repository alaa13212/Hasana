namespace Hasana.Application.Palette;

/// <summary>An item the Command palette opens.</summary>
public sealed record PaletteItem
{
    public required PaletteKind Kind { get; init; }

    public required long Id { get; init; }

    public required string Name { get; init; }

    /// <summary>What tells the item from others of its name: the project of a task, the team of a project or portfolio, a person's email; null for none.</summary>
    public string? Place { get; init; }

    /// <summary>The id of the project whose page shows the task; null for another kind and when the person may read no project the task is in.</summary>
    public long? ProjectId { get; init; }

    /// <summary>Whether the item is a closed task or an archived project.</summary>
    public bool IsClosed { get; init; }
}
