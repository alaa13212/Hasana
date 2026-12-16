namespace Hasana.Infrastructure.Activity;

/// <summary>One step of an edit script: the item at <paramref name="Index" /> of the old list for a keep or a removal, of the new list for an addition.</summary>
internal readonly record struct Edit(EditKind Kind, int Index);
