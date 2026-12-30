using System.ComponentModel;
using Hasana.Application.Agents.Tools;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What posting a Status update of a project asks.</summary>
public sealed class NewStatusUpdateForm : StatusUpdateContentBase<StatusUpdateValue>
{
    [Description("The Delivery project to post on.")]
    [Needed]
    public long ProjectId { get; set; }

    /// <summary>Whether the update the caller is still writing for the project stays a draft.</summary>
    [Description("Whether the draft of a Status update your person is writing on the project stays; false deletes it.")]
    public bool ShouldKeepDraft { get; set; }
}
