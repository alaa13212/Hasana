namespace Hasana.Infrastructure.Changes;

internal sealed class SharedReads : ISharedReads
{
    private Dictionary<(Type Type, object Key), object?>? _known;

    public async Task ShareAsync(Func<Task> steps)
    {
        if (_known is not null)
        {
            await steps();
            return;
        }

        _known = [];
        try
        {
            await steps();
        }
        finally
        {
            _known = null;
        }
    }

    public async Task<T> OnceAsync<T>(object key, Func<Task<T>> read)
    {
        if (_known is not { } known)
            return await read();

        if (known.TryGetValue((typeof(T), key), out object? kept))
            return (T)kept!;

        T answer = await read();
        known[(typeof(T), key)] = answer;
        return answer;
    }

    public void ForgetAllBut<T>()
    {
        foreach ((Type Type, object Key) fact in _known?.Keys.Where(fact => fact.Type != typeof(T)).ToList() ?? [])
            _known!.Remove(fact);
    }
}
