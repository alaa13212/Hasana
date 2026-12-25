namespace Hasana.Server.Client.Palette;

/// <summary>Entries of the Command palette under one heading, by the heading's key in <see cref="Localisation.Strings" />.</summary>
public sealed record PaletteGroup(string HeadingKey, IReadOnlyList<PaletteEntry> Entries)
{
    /// <summary>The name of the task or project the heading speaks of; null for a heading of words alone.</summary>
    public string? ItemName { get; init; }

    /// <summary>How many the heading counts, whose key then goes on with the plural form; null for a heading without a number.</summary>
    public int? Count { get; init; }

    /// <summary>How many entries of the group are still being read; zero once they are listed.</summary>
    public int AwaitedCount { get; init; }
}
