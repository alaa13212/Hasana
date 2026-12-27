namespace Hasana.Server.Client.Components;

/// <summary>A change made to what is shown, which <paramref name="make" /> makes.</summary>
public sealed class ShownChange<T>(Func<T, T> make)
{
    /// <summary>Makes the change.</summary>
    public Func<T, T> Make { get; } = make;

    /// <summary>The moment the server had accepted the change; the last there is until then.</summary>
    public long SentAt { get; set; } = long.MaxValue;

    /// <summary>Whether the change was refused or could not be sent.</summary>
    public bool HasFailed { get; set; }
}
