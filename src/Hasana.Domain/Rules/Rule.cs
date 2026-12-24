using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Rules;

/// <summary>Something a project does by itself: one trigger and one or more actions in order.</summary>
[Index(nameof(ProjectId), nameof(Position))]
public sealed class Rule : INamed, IWorkRecord, IPositioned
{
    public const int MAX_PER_PROJECT = 50;
    public const int MAX_ACTIONS = 20;

    public long Id { get; set; }

    public long ProjectId { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Where the Rule stands among its project's Rules, counting from 1.</summary>
    public int Position { get; set; }

    public bool IsOn { get; private set; }

    /// <summary>When the Rule began to wait for the days its trigger counts: made, given another trigger or switched on.</summary>
    public DateTimeOffset WaitsSince { get; private set; }

    public RuleTriggerKind TriggerKind { get; private set; }

    public RuleTriggerChoice TriggerChoice { get; private set; }

    /// <summary>The id of the section a move must reach; null for any, and once that section was removed.</summary>
    public long? TriggerSectionId { get; private set; }

    /// <summary>The status that starts the Rule; null for any.</summary>
    public WorkStatus? TriggerStatus { get; private set; }

    /// <summary>The id of the person a task must be assigned to; null for any, and once that person was removed.</summary>
    public long? TriggerPersonId { get; private set; }

    /// <summary>The id of the team a task must be assigned to or land in the Intake of; null for any, and once that team was removed.</summary>
    public long? TriggerTeamId { get; private set; }

    /// <summary>The id of the Custom field that must change; null for none, and once that field was removed.</summary>
    public long? TriggerFieldId { get; private set; }

    /// <summary>The id of the option the field must get; null for any, and once that option was removed.</summary>
    public long? TriggerOptionId { get; private set; }

    /// <summary>The id of the Tag a task must get or lose; null for any, and once that Tag was removed.</summary>
    public long? TriggerTagId { get; private set; }

    /// <summary>The date that must change or that <see cref="TriggerDayOffset" /> is counted from; null for none.</summary>
    public RuleDate? TriggerDate { get; private set; }

    /// <summary>How many days after the date the Rule starts, below zero before it; null for a trigger that waits for no day.</summary>
    public int? TriggerDayOffset { get; private set; }

    /// <summary>What <see cref="TriggerDayOffset" /> counts; null for a trigger that waits for no day.</summary>
    public RuleDayUnit? TriggerDayUnit { get; private set; }

    /// <summary>When the Rule was deleted, which leaves only its name for the histories of what it changed; null while it stands.</summary>
    public DateTimeOffset? RemovedAt { get; private set; }

    public Project Project { get; set; } = null!;

    public Section? TriggerSection { get; set; }

    public Person? TriggerPerson { get; set; }

    public Team? TriggerTeam { get; set; }

    public CustomField? TriggerField { get; set; }

    public CustomFieldOption? TriggerOption { get; set; }

    public Tag? TriggerTag { get; set; }

    /// <summary>What the Rule does, by <see cref="RuleAction.Position" />.</summary>
    public List<RuleAction> Actions { get; set; } = new();

    /// <summary>What starts the Rule.</summary>
    public RuleTrigger Trigger => new(TriggerKind, TriggerChoice, TriggerSectionId, TriggerStatus)
    {
        PersonId = TriggerPersonId,
        TeamId = TriggerTeamId,
        FieldId = TriggerFieldId,
        OptionId = TriggerOptionId,
        TagId = TriggerTagId,
        Date = TriggerDate,
        Day = TriggerDayOffset is { } offset && TriggerDayUnit is { } unit ? new RuleDay(offset, unit) : null,
    };

    /// <summary>Replaces what starts the Rule, which waits for its days from <paramref name="at" />.</summary>
    public void StartOn(RuleTrigger trigger, DateTimeOffset at)
    {
        (TriggerKind, TriggerChoice, TriggerSectionId, TriggerStatus) = (trigger.Kind, trigger.Choice, trigger.SectionId, trigger.Status);
        (TriggerPersonId, TriggerTeamId, TriggerTagId) = (trigger.PersonId, trigger.TeamId, trigger.TagId);
        (TriggerFieldId, TriggerOptionId) = (trigger.FieldId, trigger.OptionId);
        (TriggerDate, TriggerDayOffset, TriggerDayUnit) = (trigger.Date, trigger.Day?.Offset, trigger.Day?.Unit);
        WaitsSince = at;
    }

    /// <summary>Switches the Rule on, to wait for its days from <paramref name="at" />.</summary>
    public void SwitchOn(DateTimeOffset at)
    {
        IsOn = true;
        WaitsSince = at;
    }

    public void SwitchOff() => IsOn = false;

    /// <summary>Deletes the Rule for good, keeping its name.</summary>
    public void Remove(DateTimeOffset at)
    {
        RemovedAt = at;
        IsOn = false;
        Actions.Clear();
    }
}
