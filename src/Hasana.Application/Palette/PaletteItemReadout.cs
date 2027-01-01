using Hasana.Domain.Search;

namespace Hasana.Application.Palette;

/// <summary>What a <see cref="PaletteItem" /> shows besides the item's id and name.</summary>
public readonly record struct PaletteItemReadout(PaletteKind Kind, bool IsClosed, string? Place, long? ProjectId = null, Guid? LinkKey = null, bool IsPinned = false, NameMatch? Match = null);
