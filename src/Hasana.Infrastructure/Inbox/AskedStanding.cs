using Hasana.Application.Inbox;
using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Inbox;

/// <summary>What an Inbox item asks, the Decision request's question or the Wizard round's title or, as its <c>Heading</c>, what tells the Deliverable from others, if any, and where that stands now, with the <c>Note</c> the Review round was asked with, if any.</summary>
internal readonly record struct AskedStanding(string? Asked, InboxItemStanding Standing, string? Note = null, DeliverableHeading? Heading = null);
