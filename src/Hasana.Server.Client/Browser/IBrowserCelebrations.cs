using Hasana.Domain.Tasks;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Browser;

/// <summary>What plays an Appreciation in the browser.</summary>
public interface IBrowserCelebrations
{
    /// <summary>
    ///     Plays <paramref name="celebration" /> on <paramref name="canvas" />, in place of the one that plays, until it is over: at its end, on Escape, when
    ///     another begins or when the canvas leaves the page. Plays nothing for someone who asks for reduced motion.
    /// </summary>
    Task PlayAsync(ElementReference canvas, Celebration celebration);
}
