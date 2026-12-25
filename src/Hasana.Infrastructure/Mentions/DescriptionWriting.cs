using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Mentions;

/// <summary>One save of the description of <paramref name="Item" />, from what it said to what it says.</summary>
internal sealed record DescriptionWriting(DescribedItem Item, string Before, string After);
