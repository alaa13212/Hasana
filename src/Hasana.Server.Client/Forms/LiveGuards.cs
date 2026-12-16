namespace Hasana.Server.Client.Forms;

/// <summary>A <see cref="LiveGuard{TValue}" /> for each of several forms, keyed by the id of what each one edits.</summary>
public sealed class LiveGuards<TValue>
{
    private readonly Dictionary<long, LiveGuard<TValue>> _guards = new();

    /// <summary>The guard of the form that edits what has <paramref name="id" />.</summary>
    public LiveGuard<TValue> this[long id] => _guards.TryGetValue(id, out LiveGuard<TValue>? guard) ? guard : _guards[id] = new LiveGuard<TValue>();
}
