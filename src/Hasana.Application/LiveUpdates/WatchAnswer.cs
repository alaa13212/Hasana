namespace Hasana.Application.LiveUpdates;

/// <summary>What the hub answers to a <see cref="WatchList" />.</summary>
/// <param name="Refused">The items that the person may not watch.</param>
/// <param name="Changed">The items now watched that may have changed since the browser read them.</param>
public sealed record WatchAnswer(IReadOnlyList<LiveItem> Refused, IReadOnlyList<LiveItem> Changed);
