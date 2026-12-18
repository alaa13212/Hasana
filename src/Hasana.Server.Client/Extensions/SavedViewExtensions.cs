using Hasana.Application.Refusals;
using Hasana.Application.Views;

namespace Hasana.Server.Client.Extensions;

/// <summary>Reads a page's default for a screen that shows without one when it cannot be read.</summary>
public static class SavedViewExtensions
{
    /// <summary>The default of <paramref name="target" />; null when it is refused.</summary>
    public static async Task<PageDefault?> TryGetDefaultAsync(this ISavedViewService views, SavedViewTarget target)
    {
        try
        {
            return await views.GetDefaultAsync(target, CancellationToken.None);
        }
        catch (RefusedException)
        {
            return null;
        }
    }
}
