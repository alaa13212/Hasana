using Hasana.Application.People;

namespace Hasana.Application.Goals;

/// <summary>What adding or removing a Goal member asks.</summary>
public sealed class GoalMemberForm : MemberFormBase
{
    public long GoalId { get; set; }
}
