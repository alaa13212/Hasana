using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Mentions;

/// <summary>A queued end of the writing of the description of <paramref name="Item" /> by the person with <paramref name="WriterId" />.</summary>
internal sealed record WritingEnd(DescribedItem Item, long WriterId);
