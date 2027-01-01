using System.Linq.Expressions;
using Hasana.Domain;
using Hasana.Domain.SavedSearches;
using Hasana.Domain.Search;
using Hasana.Domain.Teams;

namespace Hasana.Application.Palette;

/// <summary>An item the Command palette opens.</summary>
public sealed record PaletteItem
{
    /// <summary>The Intake of the team a membership is of, as the database reads it.</summary>
    public static readonly Expression<Func<TeamMembership, PaletteItem>> FROM_INTAKE = membership =>
        new PaletteItem { Kind = PaletteKind.Intake, Id = membership.TeamId, Name = membership.Team.Name };

    /// <summary>A saved search, as the database reads it.</summary>
    public static readonly Expression<Func<SavedSearch, PaletteItem>> FROM_SAVED_SEARCH = search =>
        new PaletteItem { Kind = PaletteKind.SavedSearch, Id = search.Id, Name = search.Name, LinkKey = search.LinkKey };

    public required PaletteKind Kind { get; init; }

    public required long Id { get; init; }

    public required string Name { get; init; }

    /// <summary>What tells the item from others of its name: the project of a task, the team of a project, portfolio, goal or Form, a person's email; null for none, as for an Organisation goal.</summary>
    public string? Place { get; init; }

    /// <summary>The id of the project whose page shows the task; null for another kind and when the person may read no project the task is in.</summary>
    public long? ProjectId { get; init; }

    /// <summary>What the link of a Form or a saved search names it by; null for another kind.</summary>
    public Guid? LinkKey { get; init; }

    /// <summary>Whether the item is a closed task or goal or an archived project.</summary>
    public bool IsClosed { get; init; }

    /// <summary>Whether the person pinned the item.</summary>
    public bool IsPinned { get; init; }

    /// <summary>How well the item matches what was typed; null for an item listed while nothing is.</summary>
    public NameMatch? Match { get; init; }

    /// <summary><paramref name="item" />, with what <paramref name="readout" /> holds.</summary>
    public static PaletteItem From(INamed item, PaletteItemReadout readout) =>
        new()
        {
            Kind = readout.Kind,
            Id = item.Id,
            Name = item.Name,
            Place = readout.Place,
            ProjectId = readout.ProjectId,
            LinkKey = readout.LinkKey,
            IsClosed = readout.IsClosed,
            IsPinned = readout.IsPinned,
            Match = readout.Match,
        };
}
