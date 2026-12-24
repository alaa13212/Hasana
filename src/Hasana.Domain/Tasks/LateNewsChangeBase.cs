namespace Hasana.Domain.Tasks;

/// <summary>A change of one task that can leave a Milestone open past its date, with the news of that while it holds it.</summary>
public abstract class LateNewsChangeBase : UndoableChangeBase
{
    /// <summary>The date of the Milestone, already passed, whose passing is to be told of once the offer closes or ends; null for none.</summary>
    public DateOnly? HeldMilestoneLateFor { get; set; }
}
