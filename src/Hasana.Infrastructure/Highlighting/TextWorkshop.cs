using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Highlighting;

internal sealed class TextWorkshop(ILogger<TextWorkshop> logger) : ITextWorkshop
{
    /// <summary>How many texts are worked on at once in each kind of place.</summary>
    private const int PLACES = 3;

    private readonly Dictionary<TextPlace, SemaphoreSlim> _places = Enum.GetValues<TextPlace>().ToDictionary(place => place, _ => new SemaphoreSlim(PLACES));
    private readonly TextShares _shares = new();

    public async Task<T?> TryRunAsync<T>(TextWork<T> work, CancellationToken cancellationToken) where T : class
    {
        TimeBudget time = new(work.Limit);
        using IHeldTextPlace? held = await TryTakeAsync(work.Asker, work.Limit, cancellationToken);
        if (held is null)
            return null;

        if (work.Prepare is { } prepare)
            await time.PauseForAsync(() => held.PrepareAsync(prepare, cancellationToken));

        return await held.TryRunAsync(time.Left, work.Do, cancellationToken);
    }

    public async Task<IHeldTextPlace?> TryTakeAsync(TextAsker asker, TimeSpan limit, CancellationToken cancellationToken)
    {
        if (_shares.TryJoin(asker) is not { } share)
        {
            logger.LogWarning("Text workshop: a text was turned away, because too much work of its person waits. Place={Place} PersonId={PersonId}.", asker.Place, asker.PersonId);
            return null;
        }

        SemaphoreSlim places = _places[asker.Place];
        using CancellationTokenSource time = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        time.CancelAfter(limit);
        try
        {
            await EnterAsync(share, places, time.Token);
        }
        catch (OperationCanceledException)
        {
            _shares.Leave(asker);
            cancellationToken.ThrowIfCancellationRequested();
            logger.LogWarning("Text workshop: a text got no place in time. Place={Place} Limit={Limit}.", asker.Place, limit);
            return null;
        }

        return new HeldTextPlace(asker.Place, () =>
        {
            places.Release();
            share.Places.Release();
            _shares.Leave(asker);
        }, logger);
    }

    /// <summary>Takes one place of <paramref name="share" /> and then one of <paramref name="places" />, or neither.</summary>
    private static async Task EnterAsync(TextShare share, SemaphoreSlim places, CancellationToken cancellationToken)
    {
        await share.Places.WaitAsync(cancellationToken);
        try
        {
            await places.WaitAsync(cancellationToken);
        }
        catch
        {
            share.Places.Release();
            throw;
        }
    }
}
