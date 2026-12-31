using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Reviews;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.TaskTemplates;

/// <summary>What the task made from a <see cref="TaskTemplateTask" /> starts with as an Expected deliverable.</summary>
[Index(nameof(TaskTemplateTaskId))]
public sealed class TemplateExpectedDeliverable : ExpectedDeliverableBase, IWorkRecord
{
    public long TaskTemplateTaskId { get; set; }

    /// <summary>The id of the Template role whose filler is to approve it; null unless <see cref="ExpectedDeliverableBase.ApproverKind" /> is a role.</summary>
    public long? ApproverRoleId { get; private set; }

    [NotMapped]
    public override ExpectedApprover? NamedApprover
    {
        get => ApproverRoleId is { } roleId ? ExpectedApprover.Role(roleId) : base.NamedApprover;
        set => (base.NamedApprover, ApproverRoleId) = (value, value?.RoleId);
    }

    public TaskTemplateTask TaskTemplateTask { get; set; } = null!;

    public ProjectTemplateRole? ApproverRole { get; set; }
}
