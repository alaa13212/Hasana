namespace Hasana.Application.Capacity;

/// <summary>What a workspace admin or lead sets as one member's Weekly capacity of one measure; no value returns the member to the default.</summary>
public sealed class MemberWeeklyCapacityForm : WeeklyCapacityFormBase
{
    public long PersonId { get; set; }
}
