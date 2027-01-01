namespace Hasana.Domain.Reviews;

/// <summary>How many of the Deliverables of a Work review that are not optional are approved, out of all of those.</summary>
public readonly record struct ReviewProgress(int Approved, int Needed)
{
    /// <summary>Whether more than one Deliverable has to be approved.</summary>
    public bool HasSeveral => Needed > 1;
}
