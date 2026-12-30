using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Localisation;
using Hasana.Domain.Slack;

namespace Hasana.Application.DailyChecks;

/// <summary>What a workspace admin makes of a Daily check.</summary>
public sealed class DailyCheckForm
{
    private const int MAX_LEAVE_EMOJI = 50;

    /// <summary>The most Skip dates a check may have.</summary>
    private const int MAX_SKIP_DATES = 366;

    public long Id { get; set; }

    /// <summary>The settings as the admin read them, which tell those they changed from the others.</summary>
    [CompleteSettings]
    public DailyCheckValues Before { get; set; } = null!;

    /// <summary>The time of day of the report, in the organisation's time zone.</summary>
    public TimeOnly Time { get; set; }

    /// <summary>The language of the report; null when the code sent names no listed language.</summary>
    [ListedLanguage]
    public Language? Language { get; set; }

    /// <summary>The reasons the report mentions people for.</summary>
    [DefinedValue(Refusal.UnknownMentionReason)]
    public MentionReason Reasons { get; set; }

    /// <summary>The members of the channel the report never lists, of whom the service takes only the ids.</summary>
    [ChannelMembers]
    public IReadOnlyList<ChannelMember> LeftOut { get; set; } = [];

    /// <summary>The emoji that keep whoever has one in their Slack status out of the report, by Slack's names, with or without colons.</summary>
    [EmojiNames]
    [MaxCount(Refusal.TooManyLeaveEmoji, MAX_LEAVE_EMOJI)]
    public IReadOnlyList<string> LeaveEmoji { get; set; } = [];

    /// <summary>The Skip dates.</summary>
    [LeftToService(Refusal.SkipDatePassed)]
    [MaxCount(Refusal.TooManySkipDates, MAX_SKIP_DATES)]
    public IReadOnlyList<DateOnly> SkipDates { get; set; } = [];

    /// <summary>A form holding the settings of <paramref name="check" />, to be changed.</summary>
    public static DailyCheckForm From(DailyCheckView check)
    {
        DailyCheckForm form = new() { Id = check.Id };
        form.Take(check.Values);
        return form;
    }

    /// <summary>What the admin makes of the settings they read.</summary>
    public DailyCheckEdit ToEdit() => new(Before, new DailyCheckValues(Time, Language!, Reasons)
    {
        LeftOut = LeftOut.Distinct().ToArray(),
        LeaveEmoji = LeaveEmoji.Select(SlackEmoji.NameIn).Distinct().ToArray(),
        SkipDates = SkipDates.Distinct().Order().ToArray(),
    });

    /// <summary>Shows <paramref name="latest" /> in place of what the admin read and changed.</summary>
    public void Take(DailyCheckValues latest) =>
        (Before, Time, Language, Reasons, LeftOut, LeaveEmoji, SkipDates) = (latest, latest.Time, latest.Language, latest.Reasons, latest.LeftOut, latest.LeaveEmoji, latest.SkipDates);
}
