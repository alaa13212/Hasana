namespace Hasana.Demo.Stores;

/// <summary>Something asked of the demo site's data, done before the site next starts.</summary>
/// <param name="Name">The backup to restore; empty for the other kinds.</param>
internal sealed record DemoAction(DemoActionKind Kind, string Name)
{
    /// <summary>Reads the kind that <paramref name="word" /> names, in any case; false when it names none.</summary>
    public static bool TryReadKind(string? word, out DemoActionKind kind) =>
        Enum.TryParse(word, true, out kind) && kind.ToString().Equals(word, StringComparison.OrdinalIgnoreCase);
}

internal enum DemoActionKind
{
    Backup,
    Restore,
    Reset,
}
