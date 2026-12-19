using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>How a load of the Raw crawl into Hasana ended: the notice it gives and who started it.</summary>
internal readonly record struct ImportEnding(NoticeKind Kind, long StarterId);
