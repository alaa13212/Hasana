namespace Hasana.Domain.Organisations;

/// <summary>The organisation branding a workspace admin saves.</summary>
public sealed record BrandingValues
{
    public string Name { get; init; } = string.Empty;

    /// <summary>The brand colour of the light mode as <c>#rrggbb</c>; null for Hasana's own.</summary>
    public string? Colour { get; init; }

    /// <summary>The brand colour of the dark mode as <c>#rrggbb</c>; null for Hasana's own.</summary>
    public string? DarkColour { get; init; }

    public long? LogoId { get; init; }

    public long? DarkLogoId { get; init; }
}
