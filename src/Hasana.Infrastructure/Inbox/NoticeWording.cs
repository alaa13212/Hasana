using Hasana.Domain.AccessRequests;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Infrastructure.Appreciations;

namespace Hasana.Infrastructure.Inbox;

/// <summary>What a notice names, to be worded: its kind, who produced it by kind and name, empty for a Rule the reader may not know, the task and, for a team mention, the team, for a new connection, its client, for an infected file, its name, for a finished crawl, the items Asana did not share, for a mapping that awaits sign-off, the rows, for a row sent back or a notice about a project, portfolio, goal or Form, that item, as Project, for an Access request the kind of item asked for with its name when the recipient may read it and its owning team, none for an Organisation goal, for a closed goal its result, for a Rule that needs fixing its name, for Appreciations who gave them, and whether a description holds the mention.</summary>
internal readonly record struct NoticeWording(NoticeKind Kind, ActorKind ActorKind, string Actor, string? Task, string? Team, bool IsInDescription, string? Client = null, string? File = null, int? RefusedItems = null, int? MappingRows = null, string? Project = null, AccessItemKind? AccessKind = null, GoalStatus? GoalResult = null, string? Rule = null, AppreciationGivers? Givers = null);
