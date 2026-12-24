namespace Hasana.Domain.Tasks;

/// <summary>What a fold on My Tasks holds: a whole group, which starts open, or a part at a group's foot, which starts closed.</summary>
public enum MyTaskFoldKind
{
    WaitingOnOthers,

    CompletedThisWeek,

    WholeGroup,
}
