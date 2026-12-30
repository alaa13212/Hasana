using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Navigation;

/// <summary>Whether the person is signing out on this page, and what on it asks before that loses something.</summary>
public interface ISigningOut
{
    /// <summary>Raised when <see cref="IsUnderWay" /> changes.</summary>
    event EventHandler? Changed;

    /// <summary>Whether the person is signing out, after which the page goes whatever it holds.</summary>
    bool IsUnderWay { get; }

    /// <summary>What on the page holds changes that leaving it may lose.</summary>
    LeaveGuards Guards { get; }

    /// <summary>Whether a text on the page is sending files, which signing out would stop.</summary>
    bool IsUploading { get; }

    /// <summary>Has <see cref="IsUploading" /> ask <paramref name="isSending" /> too, until <see cref="RemoveUploads" />.</summary>
    void AddUploads(Func<bool> isSending);

    /// <summary>Has <see cref="IsUploading" /> no longer ask <paramref name="isSending" />.</summary>
    void RemoveUploads(Func<bool> isSending);

    /// <summary>Signing out begins.</summary>
    void Begin();

    /// <summary>Signing out failed, so the page stays.</summary>
    void GiveUp();
}
