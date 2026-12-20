namespace Hasana.Application.Projects;

/// <summary>What posting a Status update asks.</summary>
public sealed class NewStatusUpdateForm : StatusUpdateContentBase
{
    public long ProjectId { get; set; }
}
