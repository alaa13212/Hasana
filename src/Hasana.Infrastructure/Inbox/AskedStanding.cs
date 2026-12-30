using Hasana.Application.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>What an Inbox item asks, the Decision request's question or the Deliverable's name if any, and where that stands now, with the <c>Note</c> the Review round was asked with, or the reason someone declined to review it for, if any.</summary>
internal readonly record struct AskedStanding(string? Asked, InboxItemStanding Standing, string? Note = null);
