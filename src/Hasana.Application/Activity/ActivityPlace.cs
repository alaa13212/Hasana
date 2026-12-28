using Hasana.Domain.Activity;

namespace Hasana.Application.Activity;

/// <summary>Where an entry stands in an item's record of its own changes.</summary>
/// <param name="At">When the entry's change was made.</param>
public sealed record ActivityPlace(DateTimeOffset At, long EntryId)
{
    /// <summary>The place of <paramref name="entry" />.</summary>
    public static ActivityPlace Of(IActivityEntry entry) => new(entry.At, entry.Id);
}
