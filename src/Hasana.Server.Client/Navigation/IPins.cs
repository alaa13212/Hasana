using Hasana.Application.Pins;
using Hasana.Domain.Pins;

namespace Hasana.Server.Client.Navigation;

/// <summary>What the person signed in keeps in the side navigation, with the changes they make shown at once.</summary>
public interface IPins
{
    /// <summary>Runs after <see cref="Items" /> changed.</summary>
    event EventHandler? Changed;

    /// <summary>The Pins the menu shows, in their order.</summary>
    IReadOnlyList<PinListing> Items { get; }

    /// <summary>Whether <paramref name="subject" /> is pinned; null until the Pins are read.</summary>
    bool? IsPinned(PinSubject subject);

    /// <summary>Reads the Pins again.</summary>
    Task LoadAsync();

    /// <summary>Pins <paramref name="added" /> before <paramref name="before" />, or at the end of the menu when that is null.</summary>
    Task PinAsync(PinListing added, PinSubject? before = null);

    /// <summary>Takes <paramref name="subject" /> off the menu.</summary>
    Task UnpinAsync(PinSubject subject);

    /// <summary>Moves <paramref name="subject" /> to the place of <paramref name="placeOf" />.</summary>
    Task MoveAsync(PinSubject subject, PinSubject placeOf);
}
