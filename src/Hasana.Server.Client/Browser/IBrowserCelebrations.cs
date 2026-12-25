using Hasana.Domain.Tasks;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>What plays an Appreciation in the browser.</summary>
public interface IBrowserCelebrations
{
    /// <summary>
    ///     Plays <paramref name="celebrations" />, each a different one, together on <paramref name="canvas" />, in place of what plays, until they are over: at their end, on Escape, when
    ///     another begins or when the canvas leaves the page. Plays nothing for someone who asks for reduced motion.
    /// </summary>
    Task PlayAsync(ElementReference canvas, IReadOnlyList<Celebration> celebrations);

    /// <summary>Completes once the page shows: at once unless its tab is hidden, and also when the browser cannot tell.</summary>
    Task WhenShownAsync();
}
