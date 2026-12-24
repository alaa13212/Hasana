namespace Hasana.Server.Client.Components;

/// <summary>What the browser tells when it opens or closes a menu it shows over the page.</summary>
public sealed class MenuToggleEventArgs : EventArgs
{
    public bool IsOpen { get; set; }
}
