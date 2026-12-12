namespace Hasana.Server.Client.Browser;

/// <summary>
///     An item dropped in a list or on a board: the section it landed in (null for none) and its place among the items shown there,
///     counting from 1. <c>IsSection</c> says the item is a section, placed among the sections.
/// </summary>
public readonly record struct ItemDrop(long ItemId, long? SectionId, int Position, bool IsSection = false);
