using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What posting a Status update of a project asks.</summary>
public sealed class NewStatusUpdateForm : StatusUpdateContentBase<StatusUpdateValue>
{
    public long ProjectId { get; set; }
}
