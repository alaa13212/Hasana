using System.ComponentModel.DataAnnotations;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Activity;

/// <summary>One entry in a task's activity history: who changed what, from what, to what and when.</summary>
[Index(nameof(TaskId), nameof(At))]
public sealed class TaskActivity : ITaskScoped, IActorEntry, IDescriptionEntry
{
    public const int MAX_VALUE_LENGTH = TaskItem.MAX_NAME_LENGTH;

    public long Id { get; set; }

    public long TaskId { get; set; }

    /// <summary>The id of the person behind the change; null when it was made by no person.</summary>
    public long? ActorId { get; set; }

    public ActorKind ActorKind { get; set; }

    public DateTimeOffset At { get; set; }

    public ActivityKind Kind { get; set; }

    /// <summary>The value before, when the kind records one.</summary>
    [StringLength(MAX_VALUE_LENGTH)] public string? From { get; set; }

    /// <summary>The value after, when the kind records one.</summary>
    [StringLength(MAX_VALUE_LENGTH)] public string? To { get; set; }

    /// <summary>The value of a Custom field that the change replaced; null for none and for any other kind.</summary>
    [StringLength(MAX_VALUE_LENGTH)] public string? Replaced { get; set; }

    /// <summary>The kind of the Custom field whose values <see cref="To" /> and <see cref="Replaced" /> are; null for any other kind of entry.</summary>
    public CustomFieldKind? ValueKind { get; set; }

    /// <summary>The id of the person, team, task, project, custom field or tag the change concerns, when the kind names one.</summary>
    public long? TargetId { get; set; }

    /// <summary>The reason given for the change, when the kind records one.</summary>
    [StringLength(MAX_VALUE_LENGTH)] public string? Reason { get; set; }

    /// <summary>The id of the Rule that made the change; null for another Actor, and once the Rule's project was purged.</summary>
    public long? RuleId { get; set; }

    /// <summary>The kind of Actor whose change started the Rule, Hasana for a day that came; null when no Rule made this one.</summary>
    public ActorKind? SetOffByKind { get; set; }

    /// <summary>The id of the person behind the change that started the Rule; null when there is none.</summary>
    public long? SetOffById { get; set; }

    /// <summary>The id of the person the task is with once the change brought it to Hasana or moved it to a team; null for nobody and for any other kind.</summary>
    public long? AssigneeId { get; set; }

    /// <summary>The id of the team the task is with once the change gave it to a person or a team, brought it to Hasana or made it a Milestone; null for none and for any other kind.</summary>
    public long? AssigneeTeamId { get; set; }

    public TaskItem Task { get; set; } = null!;

    public Person? Actor { get; set; }

    public Rule? Rule { get; set; }

    public Person? SetOffBy { get; set; }

    /// <summary>The descriptions before and after, when the entry is a description change that kept them.</summary>
    public DescriptionRevision? Revision { get; set; }

    IDescriptionRevision? IDescriptionEntry.DescriptionRevision => Revision;
}
