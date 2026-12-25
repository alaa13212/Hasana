namespace Hasana.Server.Client.Forms;

/// <summary>What a form was last filled with from the server, compared with what it holds now.</summary>
public sealed class LiveGuard<TValue>
{
    private TValue? _filled;
    private TValue? _server;
    private bool _isFilled;

    /// <summary>
    ///     Whether the form, now holding <paramref name="typed" />, may take <paramref name="server" />: the first time, or when the server
    ///     or the person changed something and the person's changes are none or are the server's. Either way <paramref name="server" />
    ///     is what the form is compared with next.
    /// </summary>
    public bool ShouldFill(TValue server, TValue typed)
    {
        EqualityComparer<TValue> comparer = EqualityComparer<TValue>.Default;
        if (_isFilled && comparer.Equals(server, _server) && comparer.Equals(typed, _filled))
            return false;

        bool shouldFill = !_isFilled || comparer.Equals(typed, _filled) || comparer.Equals(typed, server);
        Filled(server);
        return shouldFill;
    }

    /// <summary>Whether the form, now holding <paramref name="typed" />, holds something else than it was filled with.</summary>
    public bool IsChanged(TValue typed) => _isFilled && !EqualityComparer<TValue>.Default.Equals(typed, _filled);

    /// <summary>Notes that the form now holds <paramref name="value" />.</summary>
    public void Filled(TValue value)
    {
        _filled = value;
        _server = value;
        _isFilled = true;
    }

    /// <summary>Runs a write the screen itself makes in the form, which does not count as typing.</summary>
    public void Prefill(Func<TValue> typed, Action write)
    {
        bool isUntouched = _isFilled && EqualityComparer<TValue>.Default.Equals(typed(), _filled);
        write();
        if (isUntouched)
            _filled = typed();
    }

    /// <summary>Lets the next server value in, once what was typed was sent or abandoned.</summary>
    public void Forget() => _isFilled = false;
}
