namespace Hasana.Application.Reviews;

/// <summary>The uploads on their way for a deliverable while it has one kind.</summary>
public sealed class DeliverableUploads
{
    private int _count;

    /// <summary>Whether any is on its way.</summary>
    public bool IsAny => _count > 0;

    /// <summary>Counts an upload that sets off when <paramref name="isSending" />, and one that ended otherwise.</summary>
    public void Count(bool isSending) => _count += isSending ? 1 : -1;
}
