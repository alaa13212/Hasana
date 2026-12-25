namespace Hasana.Demo.Stores;

/// <summary>Something asked of the demo site's data, done before the site next starts.</summary>
/// <param name="Name">The backup to restore; empty for the other kinds.</param>
internal sealed record DemoAction(DemoActionKind Kind, string Name);

internal enum DemoActionKind
{
    Backup,
    Restore,
    Reset,
}
