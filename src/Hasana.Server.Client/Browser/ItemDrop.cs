namespace Hasana.Server.Client.Browser;

/// <summary>
///     An item dropped in a list or on a board: the section it landed in (null for none) and its place among the items shown there,
///     counting from 1. <c>IsSection</c> says the item is a section, placed among the sections; <c>Group</c> is the key of the group it landed in, of a section or of a portfolio, whose items
///     <c>Position</c> then counts, null outside any.
/// </summary>
public readonly record struct ItemDrop(long ItemId, long? SectionId, int Position, bool IsSection = false, string? Group = null);
