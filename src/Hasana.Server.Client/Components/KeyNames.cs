using Hasana.Domain.Localisation;

namespace Hasana.Server.Client.Components;

/// <summary>The names the browser gives the keys screens react to.</summary>
public static class KeyNames
{
    public const string ESCAPE = "Escape";

    public const string ARROW_DOWN = "ArrowDown";

    public const string ARROW_UP = "ArrowUp";

    public const string ARROW_LEFT = "ArrowLeft";

    public const string ARROW_RIGHT = "ArrowRight";

    public const string PAGE_DOWN = "PageDown";

    public const string PAGE_UP = "PageUp";

    public const string HOME = "Home";

    public const string END = "End";

    public const string ENTER = "Enter";

    public const string SHIFT = "Shift";

    public const string TAB = "Tab";

    /// <summary>The arrow key that reads on in the language of the interface.</summary>
    public static string Onward => Language.Current.Direction == TextDirection.Ltr ? ARROW_RIGHT : ARROW_LEFT;

    /// <summary>The arrow key that reads back in the language of the interface.</summary>
    public static string Backward => Language.Current.Direction == TextDirection.Ltr ? ARROW_LEFT : ARROW_RIGHT;
}
