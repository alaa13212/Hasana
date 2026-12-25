namespace Hasana.Server.Client.Offline;

/// <summary>The texts of one person that are stored on this device until Hasana has them.</summary>
public sealed record UnsentTextList(long PersonId, IReadOnlyList<UnsentText> Items);
