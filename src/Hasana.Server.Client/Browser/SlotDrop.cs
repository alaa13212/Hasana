namespace Hasana.Server.Client.Browser;

/// <summary>
///     An item dragged from the slot list named <c>From</c>, held on the list's day <c>HeldDay</c>, and dropped on the slot named <c>To</c>: on its day
///     <c>Day</c> when the slot is a list, on its week <c>Week</c> when the slot is one, or on the whole slot. Days and weeks count from 0. <c>HeldDay</c>
///     lies outside the item's own days when it was held by its name beside its bar.
/// </summary>
public readonly record struct SlotDrop(long ItemId, string From, int HeldDay, string To, int? Day, int? Week);
