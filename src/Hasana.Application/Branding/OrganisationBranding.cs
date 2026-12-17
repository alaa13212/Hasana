using Hasana.Domain.Organisations;

namespace Hasana.Application.Branding;

/// <summary>The organisation's name, logos and brand colours.</summary>
public sealed record OrganisationBranding
{
    public string Name { get; init; } = string.Empty;

    public long? LogoId { get; init; }

    public long? DarkLogoId { get; init; }

    public string? Colour { get; init; }

    public string? DarkColour { get; init; }

    public static OrganisationBranding From(Organisation organisation) => new()
    {
        Name = organisation.Name,
        LogoId = organisation.LogoId,
        DarkLogoId = organisation.DarkLogoId,
        Colour = organisation.Colour,
        DarkColour = organisation.DarkColour,
    };

    /// <summary>A form that leaves this branding as it is, for a workspace admin to change.</summary>
    public BrandingForm ToForm() => new() { Name = Name, Colour = Colour, DarkColour = DarkColour };
}
