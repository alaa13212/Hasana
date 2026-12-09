using Hasana.Server.Client.Localisation;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserDocument" /> over <c>document.documentElement</c>.</summary>
internal sealed class BrowserDocument(IJSRuntime js) : IBrowserDocument
{
    private const string SET_ROOT_ATTRIBUTE = "document.documentElement.setAttribute";
    private const string LANG = "lang";
    private const string DIR = "dir";

    public async Task SetLanguageAsync(Language language)
    {
        try
        {
            await js.InvokeVoidAsync(SET_ROOT_ATTRIBUTE, LANG, language.Code);
            await js.InvokeVoidAsync(SET_ROOT_ATTRIBUTE, DIR, language.HtmlDirection);
        }
        catch (JSException)
        {
        }
    }
}
