using System.Runtime.CompilerServices;
using Hasana.Infrastructure.Highlighting;
using Microsoft.Extensions.Logging;

namespace Hasana.Server.Apis.Tests;

/// <summary>Gives each test, which <paramref name="world" /> tells apart, a workshop with all its places, so none waits for the texts of another.</summary>
internal sealed class OwnTextWorkshop(Func<OutsideWorld> world, ILogger<TextWorkshop> logger) : ITextWorkshop
{
    private readonly ConditionalWeakTable<OutsideWorld, TextWorkshop> _kept = new();

    private TextWorkshop Own => _kept.GetValue(world(), _ => new TextWorkshop(logger));

    public Task<T?> TryRunAsync<T>(TextWork<T> work, CancellationToken cancellationToken) where T : class => Own.TryRunAsync(work, cancellationToken);

    public Task<IHeldTextPlace?> TryTakeAsync(TextAsker asker, TimeSpan limit, CancellationToken cancellationToken) => Own.TryTakeAsync(asker, limit, cancellationToken);
}
