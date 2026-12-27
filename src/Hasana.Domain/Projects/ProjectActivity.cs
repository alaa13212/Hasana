using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Microsoft.EntityFrameworkCore;
using Hasana.Domain.Visibility;

namespace Hasana.Domain.Projects;

/// <summary>One entry in a project's activity history: who changed what, from what, to what and when.</summary>
[Index(nameof(ProjectId), nameof(At))]
public sealed class ProjectActivity : IWorkRecord, IActorEntry, IDescriptionEntry
{
    /// <summary>The room for a Project role's label, a Key resource's name, a Status update's title, what a Recorded decision decided or a Form's or Rule's name.</summary>
    public const int MAX_LABEL_OR_NAME_LENGTH = Attachment.MAX_NAME_LENGTH;

    public long Id { get; set; }

    public long ProjectId { get; set; }

    /// <summary>The id of the person behind the change; null when it was made by no person.</summary>
    public long? ActorId { get; set; }

    public ActorKind ActorKind { get; set; }

    /// <summary>The id of the Rule that made the change; null for another Actor, and once the Rule's project was purged.</summary>
    public long? RuleId { get; set; }

    public DateTimeOffset At { get; set; }

    public ProjectActivityKind Kind { get; set; }

    /// <summary>The Visibility before, for a <see cref="ProjectActivityKind.VisibilityChanged" /> entry; stored as its number, so renaming a Visibility breaks no entry.</summary>
    public ItemVisibility? FromVisibility { get; set; }

    /// <summary>The Visibility after, for a <see cref="ProjectActivityKind.VisibilityChanged" /> entry.</summary>
    public ItemVisibility? ToVisibility { get; set; }

    /// <summary>The Status cadence before, for a <see cref="ProjectActivityKind.StatusCadenceChanged" /> entry.</summary>
    public StatusCadence? FromCadence { get; set; }

    /// <summary>The Status cadence after, for a <see cref="ProjectActivityKind.StatusCadenceChanged" /> entry.</summary>
    public StatusCadence? ToCadence { get; set; }

    /// <summary>The Shift mode before, for a <see cref="ProjectActivityKind.ShiftModeChanged" /> entry; stored as its number.</summary>
    public ShiftMode? FromShiftMode { get; set; }

    /// <summary>The Shift mode after, for a <see cref="ProjectActivityKind.ShiftModeChanged" /> entry.</summary>
    public ShiftMode? ToShiftMode { get; set; }

    /// <summary>The date before, for a <see cref="ProjectActivityKind.StartDateMoved" />, <see cref="ProjectActivityKind.TargetFinishMoved" /> or <see cref="ProjectActivityKind.MilestoneMoved" /> entry; null for none.</summary>
    public DateOnly? FromDate { get; set; }

    /// <summary>The date after, for a <see cref="ProjectActivityKind.StartDateMoved" />, <see cref="ProjectActivityKind.TargetFinishMoved" /> or <see cref="ProjectActivityKind.MilestoneMoved" /> entry; null for none.</summary>
    public DateOnly? ToDate { get; set; }

    /// <summary>The id of the Milestone a milestone entry records, whose name is <see cref="ToLabelOrName" />; null for other entries.</summary>
    public long? MilestoneId { get; set; }

    /// <summary>The Project owner before, for a <see cref="ProjectActivityKind.OwnerChanged" /> entry; null for none.</summary>
    public long? FromOwnerId { get; set; }

    /// <summary>The Project owner after, for a <see cref="ProjectActivityKind.OwnerChanged" /> entry; null for none.</summary>
    public long? ToOwnerId { get; set; }

    /// <summary>The person whose Project role a <see cref="ProjectActivityKind.RoleChanged" /> entry records.</summary>
    public long? RolePersonId { get; set; }

    /// <summary>The label before a role change, the name of a Key resource taken off, the title of a Status update deleted, what a superseded Recorded decision decided, the name of a Form that sends elsewhere, or the name of the project or of its team before a change; null otherwise.</summary>
    [StringLength(MAX_LABEL_OR_NAME_LENGTH)] public string? FromLabelOrName { get; set; }

    /// <summary>The label after a role change, the name of a Key resource added or restored, the title of a Status update posted, what a Recorded decision recorded, withdrawn, reinstated or superseding decided, a Milestone's, Form's or Rule's name, that of the team whose Intake a Form came to send to, or the name of the project or of its team after a change; null otherwise.</summary>
    [StringLength(MAX_LABEL_OR_NAME_LENGTH)] public string? ToLabelOrName { get; set; }

    public Project Project { get; set; } = null!;

    public Person? RolePerson { get; set; }

    public Person? FromOwner { get; set; }

    public Person? ToOwner { get; set; }

    public Person? Actor { get; set; }

    public Rule? Rule { get; set; }

    /// <summary>The descriptions before and after, when the entry is a description change.</summary>
    public ProjectDescriptionRevision? Revision { get; set; }

    IDescriptionRevision? IDescriptionEntry.DescriptionRevision => Revision;
}
