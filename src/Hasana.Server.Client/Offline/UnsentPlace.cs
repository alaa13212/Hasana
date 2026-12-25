namespace Hasana.Server.Client.Offline;

/// <summary>Which text of Hasana something typed is for.</summary>
/// <param name="ItemId">The id of the item the text belongs to.</param>
/// <param name="HolderId">The id of the Task template that holds the item; 0 for any other item.</param>
public sealed record UnsentPlace(UnsentKind Kind, long ItemId, long HolderId = 0);
