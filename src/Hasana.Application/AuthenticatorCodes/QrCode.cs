namespace Hasana.Application.AuthenticatorCodes;

/// <summary>A QR code to draw as an SVG, its white margin included.</summary>
/// <param name="Size">The width and height of its view box, one unit a module.</param>
/// <param name="Path">The path data of its dark modules.</param>
public sealed record QrCode(int Size, string Path);
