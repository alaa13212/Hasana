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
    public string What { get; set; } = string.Empty;

    /// <summary>Why, as Markdown.</summary>
    [MaxTextLength(Refusal.RecordedDecisionWhyTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    public string Why { get; set; } = string.Empty;

    /// <summary>The ids of the people who decided; none for no one in Hasana.</summary>
    public List<long> DeciderIds { get; set; } = new();

    /// <summary>The date it was decided; null until one is picked.</summary>
    [Chosen(Refusal.MissingDecidedOn)]
    public DateOnly? DecidedOn { get; set; }

    /// <summary>The ids of the tasks it is about.</summary>
    public List<long> TaskIds { get; set; } = new();

    /// <summary>The ids of the earlier Recorded decisions on the project it supersedes.</summary>
    public List<long> SupersededDecisionIds { get; set; } = new();

    /// <summary>The ids of the decided Decision requests on the project's tasks whose Decisions it supersedes.</summary>
    public List<long> SupersededRequestIds { get; set; } = new();
}
