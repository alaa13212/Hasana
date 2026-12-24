namespace Hasana.Server.Client.Browser;

/// <summary>Whether push can be turned on in this browser.</summary>
public enum PushAbility
{
    /// <summary>The browser shows no push messages.</summary>
    Unsupported,

    /// <summary>It is an iPhone or iPad, where only a Hasana on the Home Screen shows them.</summary>
    NeedsHomeScreen,

    /// <summary>The person, or whoever manages the device, told the browser to show none from Hasana.</summary>
    Blocked,

    /// <summary>The browser asks the person first.</summary>
    Askable,

    /// <summary>The person allowed them.</summary>
    Allowed,
}
