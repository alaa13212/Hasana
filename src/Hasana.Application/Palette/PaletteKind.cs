namespace Hasana.Application.Palette;

/// <summary>A kind of item the Command palette finds by name, in the order it lists them.</summary>
public enum PaletteKind
{
    /// <summary>The Intake of a team, by the team's id and name.</summary>
    Intake,

    Project,

    Team,

    Person,

    Task,

    Portfolio,

    SavedSearch,
}
