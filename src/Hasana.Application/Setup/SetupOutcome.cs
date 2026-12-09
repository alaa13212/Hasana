namespace Hasana.Application.Setup;

/// <summary>What the Setup page tells the first workspace admin once setup has run.</summary>
/// <param name="ShouldShowLeaverNotice">Whether the page shows the notice that deactivating a leaver ends their access fastest.</param>
public sealed record SetupOutcome(bool ShouldShowLeaverNotice);
