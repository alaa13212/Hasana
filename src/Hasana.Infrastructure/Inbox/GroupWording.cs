using Hasana.Domain.Inbox;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.Inbox;

/// <summary>What the row of an Inbox group names, to be worded: its kind, who produced its notices by kind and name, for Rules their project, empty when the reader may not know it, the team of an Intake, and how many tasks it tells of.</summary>
internal readonly record struct GroupWording(NoticeKind Kind, ActorKind ActorKind, string Actor, string? Team, int Count);
