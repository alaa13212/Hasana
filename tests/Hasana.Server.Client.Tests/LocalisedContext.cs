using System.Globalization;
using Bunit;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>
/// The base for component tests: real English and Arabic strings, and JS calls answered loosely.
/// Render every screen in both <see cref="LANGUAGES"/>.
/// </summary>
public abstract class LocalisedContext : BunitContext
{
    public static readonly TheoryData<string> LANGUAGES = new(Language.LISTED);

    protected LocalisedContext()
    {
        Services.AddLocalization();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    /// <summary>Switches the culture the way Program.cs does at start; call it in the test before rendering.</summary>
    protected static void UseLanguage(string language)
    {
        CultureInfo culture = Language.CreateCulture(language);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }
}
