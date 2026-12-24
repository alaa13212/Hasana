namespace Hasana.Server.Client.Palette;

/// <summary>Entries of the Command palette under one heading, by the heading's key in <see cref="Localisation.Strings" />.</summary>
public sealed record PaletteGroup(string HeadingKey, IReadOnlyList<PaletteEntry> Entries);
