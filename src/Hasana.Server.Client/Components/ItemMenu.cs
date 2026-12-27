using Hasana.Server.Client.Palette;

namespace Hasana.Server.Client.Components;

/// <summary>What the menu of a goal, project or portfolio in a list offers, besides opening its page in a new tab and copying its link.</summary>
/// <param name="Name">The name of the item, which heads the menu.</param>
/// <param name="Href">The page of the item, relative to the app.</param>
public sealed record ItemMenu(string Name, string Href, IReadOnlyList<PaletteEntry> Entries);
