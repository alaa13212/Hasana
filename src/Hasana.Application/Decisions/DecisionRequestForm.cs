using System.Text.Json.Serialization;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Decisions;

/// <summary>What asking a Decision request asks, and changing it or asking again later.</summary>
public sealed class DecisionRequestForm : ICompositeForm
{
    public long TaskId { get; set; }

    /// <summary>The id of the request changed or asked again; null for a new one.</summary>
    public long? DecisionRequestId { get; set; }

    /// <summary>The Review type a new request is asked with; null for none.</summary>
    public long? TypeId { get; set; }

    [NotBlank(Refusal.MissingQuestion)]
    [MaxTextLength(Refusal.QuestionTooLong, DecisionRound.MAX_QUESTION_LENGTH)]
    public string Question { get; set; } = string.Empty;

    /// <summary>What the decider should know, as Markdown.</summary>
    [MaxTextLength(Refusal.DecisionContextTooLong, DecisionRound.MAX_TYPED_CONTEXT_LENGTH)]
    public string Context { get; set; } = string.Empty;

    /// <summary>The ways to go, at least two; none leaves the decider to write the answer.</summary>
    [LeftOut(Refusal.SingleOption, When = nameof(HasSingleOption))]
    public List<DecisionOptionForm> Options { get; set; } = new();

    [Chosen(Refusal.MissingDecider, When = nameof(HasNoTeam))]
    public long? DeciderId { get; set; }

    /// <summary>The team asked to route this request to a decider; null when naming a person directly.</summary>
    public long? TeamId { get; set; }

    /// <summary>The date a decision is wanted by; null for two working days from today, or for the date a changed request has.</summary>
    [LeftOut(Refusal.AnswerDueInPast, When = nameof(IsDueInPast))]
    public DateOnly? AnswerBy { get; set; }

    /// <summary>The first day that can be picked, as known where the date is picked; null where it is not known.</summary>
    [JsonIgnore]
    public EarliestDue? EarliestDue { get; set; }

    /// <summary>Whether the date picked is before the first day that can be.</summary>
    [JsonIgnore]
    public bool IsDueInPast => EarliestDue?.IsBrokenBy(AnswerBy) == true;

    /// <summary>Whether the task cannot be completed while the request is open.</summary>
    public bool IsRequired { get; set; }

    [JsonIgnore]
    public IEnumerable<object> Parts => Options;

    /// <summary>Whether there is only one way to go.</summary>
    [JsonIgnore]
    public bool HasSingleOption => Options.Count == 1;

    /// <summary>Whether no team is named to route the decision.</summary>
    public bool HasNoTeam => TeamId is null;
}
