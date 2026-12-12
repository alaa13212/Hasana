namespace Hasana.Server.Client.Browser;

/// <summary>A card dropped on a board: its task, the section it landed in (null for no section) and its place among the cards shown there, counting from 1.</summary>
public readonly record struct BoardDrop(long TaskId, long? SectionId, int Position);
