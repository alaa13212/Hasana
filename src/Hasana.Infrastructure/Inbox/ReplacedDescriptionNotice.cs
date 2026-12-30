using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>A notice that a description was replaced, and the ids of the people whose words it held.</summary>
internal readonly record struct ReplacedDescriptionNotice(Notice Notice, long[] PersonIds);
