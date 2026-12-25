using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Inbox;

/// <summary>What the row of an Inbox group, or a message about several tasks, names, to be worded: its kind, who produced its notices by kind and name, for Rules their project or the team of their Intake, empty when the reader may not know it, the team of an Intake, and how many tasks it tells of.</summary>
internal readonly record struct GroupWording(NoticeKind Kind, ActorKind ActorKind, string Actor, string? Team, int Count)
{
    /// <summary>Whether Rules of an Intake produced the notices.</summary>
    public bool IsOfIntakeRules { get; init; }

    /// <summary>The name of the project or the Intake's team whose Rules produced the notices; null when none did or the reader may not know it.</summary>
    public string? RulesOf => ActorKind == ActorKind.Rule && Actor.Length > 0 ? Actor : null;

    /// <summary>The wording of <paramref name="items" />, each about a task of its own, which need their actor, team and Rule's project and team loaded, for a reader who may know the Rules with <paramref name="knownRules" /> by name; moved Due dates of several kinds are worded as changed.</summary>
    public static GroupWording Of(IReadOnlyCollection<InboxItem> items, IReadOnlySet<long> knownRules)
    {
        InboxItem any = items.First();
        NoticeKind kind = items.All(item => item.Kind == any.Kind) ? any.Kind : NoticeKind.DueDateChanged;
        Rule? rule = items.FirstOrDefault(item => item.RuleId is { } ruleId && knownRules.Contains(ruleId))?.Rule;
        return new GroupWording(kind, any.ActorKind, any.ActorKind == ActorKind.Rule ? rule?.HolderName ?? string.Empty : any.ActorKind.NameOf(any.Actor), any.Team?.Name, items.Count) { IsOfIntakeRules = rule?.TeamId is not null };
    }
}
