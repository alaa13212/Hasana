using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Offline;

/// <summary>The descriptions and Private notes typed here without a connection, stored on this device until Hasana has them.</summary>
public interface IUnsentTexts
{
    /// <summary>Raised when a text is stored, sent, refused or discarded.</summary>
    event EventHandler? Changed;

    /// <summary>What Hasana does not have yet.</summary>
    IReadOnlyList<UnsentText> Items { get; }

    /// <summary>Reads what <paramref name="personId" /> left here, removing what anybody else did.</summary>
    Task OpenAsync(long personId);

    /// <summary>The text stored for <paramref name="place" />; null for none.</summary>
    UnsentText? Find(UnsentPlace place);

    /// <summary>Stores <paramref name="text" /> in place of what was stored for the same place; whether this device could.</summary>
    Task<bool> KeepAsync(UnsentText text);

    /// <summary>Removes <paramref name="sent" />, which Hasana now has, unless other words were stored for its place since.</summary>
    Task ForgetAsync(UnsentText sent);

    /// <summary>Removes what is stored for <paramref name="place" /> and takes it out of its open editor, which loses it.</summary>
    Task DiscardAsync(UnsentPlace place);

    /// <summary>Leaves sending the text of <paramref name="place" /> to <paramref name="editor" /> until the returned handle is disposed.</summary>
    IDisposable Hold(UnsentPlace place, IUnsentEditor editor);

    /// <summary>Sends everything that only waits for a connection.</summary>
    Task SendAsync();

    /// <summary>Saves <paramref name="picked" /> over the newer text.</summary>
    /// <exception cref="RefusedException">Hasana refuses it, such as when the text changed once more.</exception>
    Task SettleAsync(PickedText picked);

    /// <summary>Removes everything stored here.</summary>
    Task ClearAsync();
}
