using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>How a crawl ended: the notice it gives, who started it and how many items Asana did not share or Hasana did not download.</summary>
internal readonly record struct CrawlEnding(NoticeKind Kind, long StarterId, int RefusedItems);
