using System.ComponentModel;
using Hasana.Application.Agents.Tools;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Decisions;

/// <summary>What a person writes in a Recorded decision.</summary>
public abstract class RecordedDecisionContentBase
{
    /// <summary>The most people one Recorded decision names as who decided.</summary>
    public const int MAX_DECIDERS = 50;

    /// <summary>The most tasks one Recorded decision links, counting those an editor may not read and so keeps.</summary>
    public const int MAX_TASKS = 100;

    /// <summary>The most earlier decisions one Recorded decision supersedes, counting those an editor may not read and so keeps.</summary>
    public const int MAX_SUPERSEDED = 50;

    /// <summary>What was decided, in one line.</summary>
    [NotBlank(Refusal.MissingRecordedDecisionWhat)]
    [ValidDisplayName(Refusal.InvalidRecordedDecisionWhat)]
    [Description("What was decided, in one line.")]
    [Needed]
    public string What { get; set; } = string.Empty;

    /// <summary>Why, as Markdown.</summary>
    [MaxTextLength(Refusal.RecordedDecisionWhyTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    [Description("Why as Markdown.")]
    public string Why { get; set; } = string.Empty;

    /// <summary>The ids of the people who decided; none for no one in Hasana.</summary>
    [Description("The people who decided; none when nobody in Hasana did.")]
    public List<long> DeciderIds { get; set; } = new();

    /// <summary>The date it was decided; null until one is picked.</summary>
    [Chosen(Refusal.MissingDecidedOn)]
    [Description("The date it was decided, not after today.")]
    [Needed]
    public DateOnly? DecidedOn { get; set; }

    /// <summary>The ids of the tasks it is about.</summary>
    [Description("The tasks it is about.")]
    public List<long> TaskIds { get; set; } = new();

    /// <summary>The ids of the earlier Recorded decisions on the project it supersedes.</summary>
    [Description("The Recorded decisions it supersedes.")]
    public List<long> SupersededDecisionIds { get; set; } = new();

    /// <summary>The ids of the decided Decision requests on the project's tasks whose Decisions it supersedes.</summary>
    [Description("The requestIds of the task Decisions it supersedes.")]
    public List<long> SupersededRequestIds { get; set; } = new();
}
