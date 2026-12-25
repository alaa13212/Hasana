using Hasana.Infrastructure.Highlighting;

namespace Hasana.Infrastructure.Extensions;

internal static class HeldTextPlaceExtensions
{
    /// <summary>How long making ready for one step of work may take.</summary>
    private static readonly TimeSpan PREPARE_LIMIT = TimeSpan.FromSeconds(20);

    /// <summary>Does <paramref name="prepare" /> in <paramref name="place" />; ends without it when it fails or takes too long.</summary>
    public static Task PrepareAsync(this IHeldTextPlace place, Action<CancellationToken> prepare, CancellationToken cancellationToken) => place.TryRunAsync<object>(PREPARE_LIMIT, stop =>
    {
        prepare(stop);
        return null;
    }, cancellationToken);
}
