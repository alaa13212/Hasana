namespace Hasana.Server.Client.Palette;

/// <summary>The results for typed words within one place, as the Command palette offers them.</summary>
public readonly record struct PaletteResults(string Text, PalettePlace Place);
