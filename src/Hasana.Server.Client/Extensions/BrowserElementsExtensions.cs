using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Extensions;

internal static class BrowserElementsExtensions
{
    /// <summary>Moves an item with <paramref name="move" /> and keeps its handle focused; does nothing at either end of the list.</summary>
    public static async Task NudgeAsync(this IBrowserElements elements, ListNudge nudge, Func<Task> move)
    {
        if (!nudge.IsWithinList)
            return;

        await move();
        await elements.FocusAsync(nudge.HandleId);
    }
}
