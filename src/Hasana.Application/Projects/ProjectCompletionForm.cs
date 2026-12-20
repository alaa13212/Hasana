namespace Hasana.Application.Projects;

/// <summary>What completing or reopening a Delivery project asks: the project and whether it is completed from now on.</summary>
public sealed class ProjectCompletionForm
{
    public long ProjectId { get; set; }

    public bool IsCompleted { get; set; }
}
