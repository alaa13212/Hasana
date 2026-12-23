namespace Hasana.Server.Client.Components;

/// <summary>A heading of an <see cref="ItemTable{TItem}" />: the column's name and the class its cells share, which says when a narrow table leaves the column out.</summary>
public sealed record ItemColumn(string Name, string? Class = null);
