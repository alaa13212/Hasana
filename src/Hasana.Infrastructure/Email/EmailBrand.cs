namespace Hasana.Infrastructure.Email;

/// <summary>The organisation branding an email carries: its name, light mode colour as <c>#rrggbb</c> and logo as a PNG.</summary>
internal sealed record EmailBrand(string OrganisationName, string? Colour, byte[]? Logo);
