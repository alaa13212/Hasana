using Hasana.Application.Refusals;
using Hasana.Application.Views;

namespace Hasana.Server.Client.Extensions;

/// <summary>Reads a page's default and its shared views.</summary>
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

    /// <summary>The latest version of the shared view with <paramref name="viewId" /> of <paramref name="target" />; null once it is gone or when the page refuses.</summary>
    public static async Task<SavedViewSummary?> TryGetViewAsync(this ISavedViewService views, SavedViewTarget target, long viewId)
    {
        try
        {
            return (await views.GetViewAsync(new ViewReference { Target = target, ViewId = viewId }, CancellationToken.None)).View;
        }
        catch (RefusedException)
        {
            return null;
        }
    }
}
