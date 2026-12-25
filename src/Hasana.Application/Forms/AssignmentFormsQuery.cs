using Hasana.Application.Tasks;

namespace Hasana.Application.Forms;

/// <summary>What looking for the Forms of an assignment asks: the task, and the person, the team or both it is to be assigned to, as in an <see cref="AssignTaskForm" />.</summary>
public sealed class AssignmentFormsQuery
{
    public long TaskId { get; set; }

    /// <summary>The id of the person; null for a team alone.</summary>
    public long? PersonId { get; set; }

    /// <summary>The id of the team; null to leave it to the person's memberships.</summary>
    public long? TeamId { get; set; }
}
