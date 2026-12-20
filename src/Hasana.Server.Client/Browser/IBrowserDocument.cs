using Hasana.Domain.Localisation;

namespace Hasana.Server.Client.Browser;

/// <summary>The page as a whole: its root <c>&lt;html&gt;</c> element and whether it shows.</summary>
public interface IBrowserDocument
{
    /// <summary>Sets <c>lang</c> and <c>dir</c> on <c>&lt;html&gt;</c> to <paramref name="language" />.</summary>
    Task SetLanguageAsync(Language language);

    /// <summary>Runs <paramref name="hidden" /> whenever the page is hidden or left, until the returned handle is disposed.</summary>
    Task<IAsyncDisposable> WatchHiddenAsync(Func<Task> hidden);

    /// <summary>Whether the screen is narrower than 64rem, where panes show over the page instead of beside it.</summary>
    Task<bool> IsNarrowAsync();
}
