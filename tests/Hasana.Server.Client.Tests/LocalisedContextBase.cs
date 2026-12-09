using Bunit;
using Hasana.Server.Client.DependencyInjection;
using Hasana.Server.Client.Localisation;

namespace Hasana.Server.Client.Tests;

/// <summary>The base for component tests: the interface's own services and strings, with JS calls answered loosely.</summary>
public abstract class LocalisedContextBase : BunitContext
{
    /// <summary>The code of every listed language, for theories that render a screen in each.</summary>
    public static readonly TheoryData<string> LANGUAGES = new(Language.LISTED.Select(language => language.Code));

    protected LocalisedContextBase()
    {
        Services.AddServerClient();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    /// <summary>Applies the listed language with this code, as the app does at start.</summary>
    protected static Language UseLanguage(string code)
    {
        Language language = Language.Find(code) ?? throw new ArgumentException($"{code} is not a listed language.", nameof(code));
        language.Apply();
        return language;
    }
}
