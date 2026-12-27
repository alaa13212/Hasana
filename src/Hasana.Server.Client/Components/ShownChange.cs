namespace Hasana.Server.Client.Components;

/// <summary>A change made to what is shown, which <paramref name="make" /> makes and <paramref name="sent" /> sends.</summary>
public sealed class ShownChange<T>(Func<T, T> make, SentChange sent) where T : class
{
    /// <summary>Makes the change.</summary>
    public Func<T, T> Make { get; } = make;

    /// <summary>The sending of the change.</summary>
    public SentChange Sent { get; } = sent;

    /// <summary>The id of the one task the change is of, which waits for no change of another task; null for any other change.</summary>
    public long? TaskId { get; init; }

    /// <summary>What was read when the change was made; null before the first read.</summary>
    public T? Before { get; init; }

    /// <summary>The changes that <see cref="Before" /> did not hold yet.</summary>
    public IReadOnlyList<ShownChange<T>> Earlier { get; init; } = [];

    /// <summary>Whether the last read began after the server had accepted the change.</summary>
    public bool IsRead { get; set; }

    /// <summary>Whether the change is to show.</summary>
    public bool IsHeld => !Sent.HasFailed && !Sent.IsUndone;

    /// <summary>Whether <paramref name="later" /> is sent after this one, as anything but a change of another task alone is.</summary>
    public bool IsBefore(ShownChange<T> later) => later.TaskId is null || TaskId is null || TaskId == later.TaskId;

    /// <summary>The same change as another state shows it, or with something else shown before it.</summary>
    public ShownChange<T> With(T? before, IReadOnlyList<ShownChange<T>> earlier) => new(Make, Sent) { TaskId = TaskId, Before = before, Earlier = earlier, IsRead = IsRead };
}
