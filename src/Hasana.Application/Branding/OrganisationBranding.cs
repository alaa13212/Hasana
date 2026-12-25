using Hasana.Domain.Localisation;
using Hasana.Domain.Organisations;

namespace Hasana.Application.Branding;

/// <summary>The organisation's name, logos and brand colours, and the language it speaks to whoever has no other.</summary>
public sealed record OrganisationBranding
{
    /// <summary>The branding before setup, or before it is read.</summary>
    public static readonly OrganisationBranding NONE = new();

    public string Name { get; init; } = string.Empty;

    public long? LogoId { get; init; }

    public long? DarkLogoId { get; init; }

    public string? Colour { get; init; }

    public string? DarkColour { get; init; }

    /// <summary>The organisation's language; null before setup.</summary>
    public Language? DefaultLanguage { get; init; }

    public static OrganisationBranding From(Organisation organisation) => new()
    {
        Name = organisation.Name,
        LogoId = organisation.LogoId,
        DarkLogoId = organisation.DarkLogoId,
        Colour = organisation.Colour,
        DarkColour = organisation.DarkColour,
        DefaultLanguage = organisation.DefaultLanguage,
    };

    /// <summary>A form that leaves this branding as it is, for a workspace admin to change.</summary>
    public BrandingForm ToForm() => new() { Name = Name, Colour = Colour, DarkColour = DarkColour };
}
