using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Pictures;

/// <summary>What choosing the part of a picture to keep needs from the browser.</summary>
public interface IBrowserPictureCrop
{
    /// <summary>
    ///     Puts the file picked in <paramref name="input" />, a file input, on <paramref name="stage" />, where the person then moves and zooms it, and forgets the pick;
    ///     null when nothing is picked.
    /// </summary>
    Task<PickedPicture?> OpenAsync(ElementReference input, ElementReference stage);

    /// <summary>The part of the picture that <paramref name="stage" /> shows, as a picture file; null when it cannot be drawn.</summary>
    Task<byte[]?> DrawAsync(ElementReference stage);

    /// <summary>Takes the picture off <paramref name="stage" />.</summary>
    Task ClearAsync(ElementReference stage);
}
