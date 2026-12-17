namespace Hasana.Application.Branding;

/// <summary>A logo picture read from <paramref name="Content" />, which the receiver disposes, and whether every visitor may see it.</summary>
public sealed record LogoContent(Stream Content, string ContentType, bool IsPublic);
