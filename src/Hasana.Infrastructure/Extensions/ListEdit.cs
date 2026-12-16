namespace Hasana.Infrastructure.Extensions;

/// <summary>One step that turns one list into another: the item at <paramref name="Index" /> of the old list for a keep or a removal, of the new list for an addition.</summary>
internal readonly record struct ListEdit(ListEditKind Kind, int Index);
