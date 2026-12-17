using Hasana.Application.Branding;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>What branding needs from the browser: reading a picked logo and applying the colours and icons to the page.</summary>
public interface IBrowserBranding
{
    /// <summary>
    ///     The file picked in <paramref name="input" />, a file input, with the PNG pictures drawn from it, and forgets the pick;
    ///     null when nothing is picked.
    /// </summary>
    Task<PickedLogo?> ReadLogoAsync(ElementReference input);

    /// <summary>Gives the open page the colours and icons of <paramref name="branding" />.</summary>
    Task ApplyAsync(OrganisationBranding branding);
}
