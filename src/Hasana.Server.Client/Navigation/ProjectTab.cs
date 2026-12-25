using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Navigation;

/// <summary>A tab of a project's page: its element id, the key of its name, its icon and its address.</summary>
public sealed record ProjectTab(string Id, string NameKey, IconName Icon, string Href)
{
    /// <summary>Whether the page shows the tab.</summary>
    public bool IsSelected { get; init; }
}
