using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Localisation;

namespace Hasana.Application.DailyChecks;

/// <summary>What a workspace admin makes of a Daily check.</summary>
public sealed class DailyCheckForm
{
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

    /// <summary>A form holding the settings of <paramref name="check" />, to be changed.</summary>
    public static DailyCheckForm From(DailyCheckView check)
    {
        DailyCheckForm form = new() { Id = check.Id };
        form.Take(check.Values);
        return form;
    }

    /// <summary>What the admin makes of the settings they read.</summary>
    public DailyCheckEdit ToEdit() => new(Before, new DailyCheckValues(Time, Language!) { Reasons = Reasons });

    /// <summary>Shows <paramref name="latest" /> in place of what the admin read and changed.</summary>
    public void Take(DailyCheckValues latest) => (Before, Time, Language, Reasons) = (latest, latest.Time, latest.Language, latest.Reasons);
}
