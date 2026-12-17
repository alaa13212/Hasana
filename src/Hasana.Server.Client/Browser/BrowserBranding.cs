using Hasana.Application.Branding;
using Hasana.Application.Refusals;
using Hasana.Domain.Organisations;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Browser;

/// <summary><see cref="IBrowserBranding" /> over <c>js/branding.js</c>.</summary>
internal sealed class BrowserBranding(IJSRuntime js) : IBrowserBranding
{
    private const string IMPORT = "import";
    private const string MODULE = "./js/branding.js";
    private const string READ_LOGO = "readLogo";
    private const string APPLY = "apply";
    private const string DEFAULT_ICON = "icon-192.png";

    public async Task<PickedLogo?> ReadLogoAsync(ElementReference input)
    {
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            Drawn? drawn = await module.InvokeAsync<Drawn?>(READ_LOGO, input, LogoUpload.SIZE_LIMIT);
            return drawn is null ? null : Read(drawn);
        }
        catch (JSException)
        {
            return new PickedLogo(null, null, Refusal.InvalidLogo);
        }
    }

    public async Task ApplyAsync(OrganisationBranding branding)
    {
        object page = new
        {
            Css = BrandStyle.Css(branding.Colour, branding.DarkColour),
            Favicon = branding.LogoId is { } favicon ? BrandingRoutes.LogoPathOf(favicon, LogoImage.Favicon) : DEFAULT_ICON,
            HomeIcon = branding.LogoId is { } icon ? BrandingRoutes.LogoPathOf(icon, LogoImage.HomeIcon) : DEFAULT_ICON,
        };
        try
        {
            await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>(IMPORT, MODULE);
            await module.InvokeVoidAsync(APPLY, page);
        }
        catch (JSException)
        {
        }
    }

    private static PickedLogo Read(Drawn drawn)
    {
        if (drawn.IsTooLarge)
            return new PickedLogo(null, null, Refusal.LogoTooLarge);
        if (drawn.Content is null)
            return new PickedLogo(null, null, Refusal.InvalidLogo);

        LogoUpload upload = new()
        {
            Content = Convert.FromBase64String(drawn.Content),
            EmailPng = Convert.FromBase64String(drawn.EmailPng!),
            Favicon = Convert.FromBase64String(drawn.Favicon!),
            HomeIcon = Convert.FromBase64String(drawn.HomeIcon!),
        };
        return new PickedLogo(upload, drawn.Preview);
    }

    /// <summary>What the script made of a picked file, each picture in base64.</summary>
    private sealed record Drawn(bool IsTooLarge, string? Content, string? EmailPng, string? Favicon, string? HomeIcon, string? Preview);
}
