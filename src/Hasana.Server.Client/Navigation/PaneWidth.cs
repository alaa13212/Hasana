namespace Hasana.Server.Client.Navigation;

/// <summary><see cref="IPaneWidth" /> kept while the app is open.</summary>
internal sealed class PaneWidth : IPaneWidth
{
    public bool IsExpanded { get; set; }
}
