using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Localisation;

namespace Hasana.Application.DailyChecks;

/// <summary>A new Daily check.</summary>
public sealed class NewDailyCheckForm
{
    private static readonly TimeOnly USUAL_TIME = new(10, 0);

    /// <summary>Slack's id of the channel.</summary>
    [RequiredText(Refusal.MissingSlackChannel, DailyCheck.MAX_CHANNEL_ID_LENGTH)]
    public string ChannelId { get; set; } = string.Empty;

    /// <summary>The time of day of the report, in the organisation's time zone.</summary>
    public TimeOnly Time { get; set; } = USUAL_TIME;

    /// <summary>The language of the report; null when the code sent names no listed language.</summary>
    [ListedLanguage]
    public Language? Language { get; set; } = Language.Current;

    /// <summary>The reasons the report mentions people for.</summary>
    [DefinedValue(Refusal.UnknownMentionReason)]
    public MentionReason Reasons { get; set; } = DailyCheckValues.FIRST_REASONS;

    public DailyCheckValues ToValues() => new(Time, Language!) { Reasons = Reasons };
}
