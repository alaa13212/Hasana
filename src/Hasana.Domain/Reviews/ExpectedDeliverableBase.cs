using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.People;
using Hasana.Domain.Teams;

namespace Hasana.Domain.Reviews;

/// <summary>What is asked of an Expected deliverable, on a task or in a template.</summary>
public abstract class ExpectedDeliverableBase
{
    public const int MAX_NAME_LENGTH = Deliverable.MAX_NAME_LENGTH;

    public const int MAX_NOTE_LENGTH = 500;

    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public long Id { get; set; }

    /// <summary>The id of the kind of deliverable expected; null for none.</summary>
    public long? KindId { get; set; }

    /// <summary>Empty when it goes by the name of its kind.</summary>
    [StringLength(MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    [StringLength(MAX_NOTE_LENGTH)] public string Note { get; set; } = string.Empty;

    /// <summary>How who is to approve it is named; null for nobody.</summary>
    public ExpectedApproverKind? ApproverKind { get; private set; }

    /// <summary>The id of the person who is to approve it; null unless <see cref="ApproverKind" /> is a person.</summary>
    public long? ApproverId { get; private set; }

    /// <summary>The id of the team that is to approve it; null unless <see cref="ApproverKind" /> is a team.</summary>
    public long? ApproverTeamId { get; private set; }

    /// <summary>Who is to approve it; null for nobody.</summary>
    [NotMapped]
    public virtual ExpectedApprover? NamedApprover
    {
        get => ApproverKind is { } kind ? new ExpectedApprover(kind, ApproverId ?? ApproverTeamId) : null;
        set => (ApproverKind, ApproverId, ApproverTeamId) = (value?.Kind, value?.PersonId, value?.TeamId);
    }

    /// <summary>Whether it has neither a name nor a kind, as one whose kind is gone.</summary>
    [NotMapped]
    public bool IsNameless => Name.Length == 0 && KindId is null;

    /// <summary>What it goes by; needs its kind loaded.</summary>
    [NotMapped]
    public ExpectedDeliverableName GoesBy => ExpectedDeliverableName.Of(Name, Kind is null ? null : (Kind.Name, Kind.Carries));

    /// <summary>What the asking side set on it.</summary>
    [NotMapped]
    public ExpectedDeliverableValues Values
    {
        get => new(KindId, Name, Note, NamedApprover);
        init => (KindId, Name, Note, NamedApprover) = (value.KindId, value.Name, value.Note, value.Approver);
    }

    public DeliverableKind? Kind { get; set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public Person? Approver { get; set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public Team? ApproverTeam { get; set; }
}
