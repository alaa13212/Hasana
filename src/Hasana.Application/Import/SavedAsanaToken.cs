using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>What is shown of the saved token: its last characters, who saved it and when.</summary>
public sealed record SavedAsanaToken(string Ending, string SavedByName, DateTimeOffset SavedAt)
{
    /// <summary>The shown part of the token of <paramref name="import" />, whose <see cref="AsanaImport.TokenSavedBy" /> is loaded.</summary>
    public static SavedAsanaToken From(AsanaImport import) => new(import.TokenEnding, import.TokenSavedBy.Name, import.TokenSavedAt);
}
