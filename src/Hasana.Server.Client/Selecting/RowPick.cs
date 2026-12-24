namespace Hasana.Server.Client.Selecting;

/// <summary>A row a person picks, by its element id, and the row that is highlighted or open meanwhile, which a new Selection starts with; null for none.</summary>
public readonly record struct RowPick(string ElementId, string? CurrentElementId);
