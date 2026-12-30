using Hasana.Domain.Localisation;

namespace Hasana.Server.Client.Browser;

/// <summary>The page as a whole: its root <c>&lt;html&gt;</c> element and whether it shows.</summary>
public interface IBrowserDocument
{
    /// <summary>Sets <c>lang</c> and <c>dir</c> on <c>&lt;html&gt;</c> to <paramref name="language" />.</summary>
    Task SetLanguageAsync(Language language);

    /// <summary>Whether the page is hidden now, such as in a tab behind another.</summary>
    Task<bool> IsHiddenAsync();

    /// <summary>Runs <paramref name="hidden" /> whenever the page is hidden or left, until the returned handle is disposed.</summary>
    Task<IAsyncDisposable> WatchHiddenAsync(Func<Task> hidden);

    /// <summary>Runs <paramref name="left" /> as the page is closed or left for another, until the returned handle is disposed.</summary>
    Task<IAsyncDisposable> WatchLeftAsync(Func<Task> left);

    /// <summary>Runs <paramref name="shown" /> whenever the page shows again after it was hidden, until the returned handle is disposed.</summary>
    Task<IAsyncDisposable> WatchShownAsync(Func<Task> shown);

    /// <summary>
    ///     Runs <paramref name="changed" /> before it returns and then whenever it changes with whether the screen is narrower than 40rem,
    ///     where nothing is dragged and menus open as sheets from the bottom, until the returned handle is disposed.
    /// </summary>
    Task<IAsyncDisposable> WatchPhoneAsync(Func<bool, Task> changed);

    /// <summary>Completes once the browser has drawn what the page holds now, at once while the page is hidden.</summary>
    Task WhenDrawnAsync();

    /// <summary>Whether the screen is narrower than 64rem, where panes show over the page instead of beside it.</summary>
    Task<bool> IsNarrowAsync();

    /// <summary>Goes back to the page of Hasana open before this one in the same tab; false when there is none.</summary>
    Task<bool> GoBackAsync();

    /// <summary>Goes back when the page of Hasana open before this one in the same tab is the one at <paramref name="path" />; false when it is not.</summary>
    Task<bool> GoBackToAsync(string path);

    /// <summary>Goes to the entry of this tab's history at <paramref name="place" />; false when that one shows already.</summary>
    Task<bool> GoToPlaceAsync(int place);

    /// <summary>Runs <paramref name="pressed" /> with the address on this site and the name of each link pressed that names one thing, before the page it leads to opens, until the returned handle is disposed.</summary>
    Task<IAsyncDisposable> WatchPressedLinksAsync(Action<string, string> pressed);

    /// <summary>
    ///     Runs <paramref name="neared" /> with the address of each link of this site, and of each task that opens beside the page, that the pointer or focus rests on, or that is pressed, which it then
    ///     says, until the returned handle is disposed; never for a person whose browser is to save data.
    /// </summary>
    Task<IAsyncDisposable> WatchNearedAsync(Action<string, bool> neared);
}
