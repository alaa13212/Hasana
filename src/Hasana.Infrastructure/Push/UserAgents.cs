using Hasana.Domain.Push;

namespace Hasana.Infrastructure.Push;

/// <summary>Reads the browser and operating system out of what a browser calls itself.</summary>
internal static class UserAgents
{
    /// <summary>What marks each browser, those that also name another first.</summary>
    private static readonly (string Mark, PushBrowser Browser)[] BROWSERS =
    [
        ("Edg", PushBrowser.Edge),
        ("OPR/", PushBrowser.Opera),
        ("SamsungBrowser/", PushBrowser.Samsung),
        ("Firefox/", PushBrowser.Firefox),
        ("FxiOS/", PushBrowser.Firefox),
        ("Chrome/", PushBrowser.Chrome),
        ("CriOS/", PushBrowser.Chrome),
        ("AppleWebKit/", PushBrowser.Safari),
    ];

    /// <summary>What marks each system, those that also name another first.</summary>
    private static readonly (string Mark, PushSystem System)[] SYSTEMS =
    [
        ("iPhone", PushSystem.IPhone),
        ("iPad", PushSystem.IPad),
        ("Android", PushSystem.Android),
        ("CrOS", PushSystem.ChromeOs),
        ("Windows", PushSystem.Windows),
        ("Macintosh", PushSystem.MacOs),
        ("Linux", PushSystem.Linux),
    ];

    public static PushBrowser BrowserOf(string userAgent) => BROWSERS.FirstOrDefault(entry => userAgent.Contains(entry.Mark, StringComparison.Ordinal)).Browser;

    /// <summary>The system <paramref name="userAgent" /> names, a Mac that <paramref name="hasTouch" /> being an iPad.</summary>
    public static PushSystem SystemOf(string userAgent, bool hasTouch)
    {
        PushSystem system = SYSTEMS.FirstOrDefault(entry => userAgent.Contains(entry.Mark, StringComparison.Ordinal)).System;
        return system == PushSystem.MacOs && hasTouch ? PushSystem.IPad : system;
    }
}
