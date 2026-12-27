using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What posting a Status update of a project asks.</summary>
public sealed class NewStatusUpdateForm : StatusUpdateContentBase<StatusUpdateValue>
{
    public long ProjectId { get; set; }

    /// <summary>Whether the update the caller is still writing for the project stays a draft.</summary>
    public bool ShouldKeepDraft { get; set; }
}
