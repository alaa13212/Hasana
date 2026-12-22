using Hasana.Domain.Extensions;

namespace Hasana.Server.Client.Extensions;

/// <summary>Lengths written for a stylesheet.</summary>
public static class PixelExtensions
{
    /// <summary><paramref name="length" /> in CSS pixels, such as <c>34px</c>, whatever the culture.</summary>
    public static string ToPixels(this int length) => $"{length.ToInvariantString()}px";
}
