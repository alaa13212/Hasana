namespace Hasana.Application.Import;

/// <summary>What is shown of the saved token: its last characters, who saved it and when.</summary>
public sealed record SavedAsanaToken(string Ending, string SavedByName, DateTimeOffset SavedAt);
