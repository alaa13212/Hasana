using System.Globalization;
using Hasana.Domain.Localisation;
using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Localisation;

/// <summary>The interface language of this browser: the member's pick, else the browser's language, else the workspace default.</summary>
public sealed class LanguageSelection(IBrowserStorage storage, IBrowserDocument document, NavigationManager navigation)
{
    private const string STORAGE_KEY = "hasana.language";

    /// <summary>Applies the selected language to the app's culture and to <c>&lt;html&gt;</c>.</summary>
    public async Task StartAsync()
    {
        Language language = Language.Resolve(await storage.GetAsync(STORAGE_KEY), CultureInfo.CurrentUICulture);
        language.Apply();
        await document.SetLanguageAsync(language);
    }

    /// <summary>Remembers the member's pick and reloads in it; false, with no reload, when the browser blocks storage.</summary>
    public async Task<bool> PickAsync(Language language)
    {
        if (!await storage.SetAsync(STORAGE_KEY, language.Code))
            return false;

        navigation.Refresh(forceReload: true);
        return true;
    }
}
