using System.Runtime.CompilerServices;
using Hasana.Application.LiveUpdates;
using Hasana.Server.Apis.LiveUpdates;

namespace Hasana.Server.Apis.Tests;

/// <summary>Remembers for each test, which <paramref name="world" /> tells apart and which has a clock of its own, the live updates sent for it.</summary>
internal sealed class OwnRecentChanges(Func<OutsideWorld> world, LiveUpdateSettings settings, TimeProvider clock) : IRecentChanges
{
    private readonly ConditionalWeakTable<OutsideWorld, RecentChanges> _kept = new();

    private RecentChanges Own => _kept.GetValue(world(), _ => new RecentChanges(settings, clock));

    public void Remember(IReadOnlyList<LiveItem> items) => Own.Remember(items);

    public IReadOnlyList<LiveItem> NamedWithin(TimeSpan period, IReadOnlyCollection<LiveItem> items) => Own.NamedWithin(period, items);
}
