namespace Hasana.Application.Tasks;

/// <summary>What putting an offered tag on a task asks.</summary>
public sealed class AddTagForm
{
    public long TaskId { get; set; }

    public long TagId { get; set; }
}
