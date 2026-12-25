using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Highlighting;

namespace Hasana.Infrastructure.RichText;

/// <summary>The place the work on one file is done in, and the time all its steps share.</summary>
internal sealed record FileWork(IHeldTextPlace Place, TimeBudget Time)
{
    /// <summary>Does <paramref name="prepare" /> without taking from the time of the other steps; ends without it when it fails or takes too long.</summary>
    public Task PrepareAsync(Action<CancellationToken> prepare, CancellationToken cancellationToken) => Time.PauseForAsync(() => Place.PrepareAsync(prepare, cancellationToken));

    /// <summary>The answer of <paramref name="step" />; null when it gives none within the time left or fails.</summary>
    public Task<T?> TryRunAsync<T>(Func<CancellationToken, T?> step, CancellationToken cancellationToken) where T : class => Place.TryRunAsync(Time.Left, step, cancellationToken);
}
