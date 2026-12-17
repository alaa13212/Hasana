using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Organisations;

namespace Hasana.Application.Branding;

/// <summary>What a workspace admin saves under Branding; a logo not sent stays as it is.</summary>
public sealed class BrandingForm
{
    [ValidDisplayName(Refusal.MissingOrganisationName)]
    public string Name { get; set; } = string.Empty;

    /// <summary>The brand colour of the light mode as <c>#rrggbb</c>; empty, with <see cref="DarkColour" />, for Hasana's own.</summary>
    [ValidColour(Refusal.InvalidBrandColour)]
    [ReadableColour(ColourMode.Light, Refusal.LowContrastBrandColour)]
    public string? Colour { get; set; }

    /// <summary>The brand colour of the dark mode, written as <see cref="Colour" /> is.</summary>
    [ValidColour(Refusal.InvalidBrandColour)]
    [ReadableColour(ColourMode.Dark, Refusal.LowContrastDarkBrandColour)]
    public string? DarkColour { get; set; }

    /// <summary>A new main logo; null to keep the one there is.</summary>
    [LogoWithinLimit(Refusal.LogoTooLarge, Unless = nameof(ShouldRemoveLogo))]
    public LogoUpload? Logo { get; set; }

    /// <summary>A new dark logo; null to keep the one there is.</summary>
    [LogoWithinLimit(Refusal.LogoTooLarge, Unless = nameof(ShouldRemoveLogo))]
    public LogoUpload? DarkLogo { get; set; }

    /// <summary>Whether both logos are removed.</summary>
    public bool ShouldRemoveLogo { get; set; }

    /// <summary>Whether the dark logo is removed.</summary>
    public bool ShouldRemoveDarkLogo { get; set; }
}
