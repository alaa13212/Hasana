namespace Hasana.Application.Tasks;

/// <summary>What taking a tag off a task asks.</summary>
public sealed class RemoveTagForm
{
    public long TaskId { get; set; }

    public long TagId { get; set; }
}
