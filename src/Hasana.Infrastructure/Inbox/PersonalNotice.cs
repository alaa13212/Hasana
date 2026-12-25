using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>A notice as the person with <paramref name="RecipientId" /> gets it.</summary>
internal readonly record struct PersonalNotice(Notice Notice, long RecipientId);
