using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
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

    public bool IsOn { get; set; }

    public RuleTriggerKind TriggerKind { get; private set; }

    public RuleTriggerChoice TriggerChoice { get; private set; }

    /// <summary>The id of the section a move must reach; null for any, and once that section was removed.</summary>
    public long? TriggerSectionId { get; private set; }

    /// <summary>The status that starts the Rule; null for any.</summary>
    public WorkStatus? TriggerStatus { get; private set; }

    /// <summary>When the Rule was deleted, which leaves only its name for the histories of what it changed; null while it stands.</summary>
    public DateTimeOffset? RemovedAt { get; private set; }

    public Project Project { get; set; } = null!;

    public Section? TriggerSection { get; set; }

    /// <summary>What the Rule does, by <see cref="RuleAction.Position" />.</summary>
    public List<RuleAction> Actions { get; set; } = new();

    /// <summary>What starts the Rule.</summary>
    public RuleTrigger Trigger => new(TriggerKind, TriggerChoice, TriggerSectionId, TriggerStatus);

    /// <summary>Replaces what starts the Rule.</summary>
    public void StartOn(RuleTrigger trigger) =>
        (TriggerKind, TriggerChoice, TriggerSectionId, TriggerStatus) = (trigger.Kind, trigger.Choice, trigger.SectionId, trigger.Status);

    /// <summary>Deletes the Rule for good, keeping its name.</summary>
    public void Remove(DateTimeOffset at)
    {
        RemovedAt = at;
        IsOn = false;
        Actions.Clear();
    }
}
