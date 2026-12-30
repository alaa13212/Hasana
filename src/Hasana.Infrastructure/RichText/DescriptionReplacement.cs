using Hasana.Domain.Activity;
using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.RichText;

/// <summary>A save that made the description of <paramref name="Item" /> say something other than <paramref name="Previous" />.</summary>
/// <param name="Written">The text as it was sent.</param>
/// <param name="Revision">What the history of the description keeps of the change; null when it took back an earlier one of its writer.</param>
internal readonly record struct DescriptionReplacement(IDescribed Item, string Previous, WrittenText Written, IDescriptionRevision? Revision);
