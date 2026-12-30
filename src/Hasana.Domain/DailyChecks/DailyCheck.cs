using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Calendar;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.DailyChecks;

/// <summary>A report posted in one Slack channel on Working days about that channel's members, and how far today's report is.</summary>
[Index(nameof(ChannelId), IsUnique = true)]
public sealed class DailyCheck
{
    public const int MAX_CHANNEL_ID_LENGTH = 50;

    private const int MAX_CHANNEL_NAME_LENGTH = 200;

    public long Id { get; set; }

    /// <summary>Slack's id of the channel.</summary>
    [StringLength(MAX_CHANNEL_ID_LENGTH)] public string ChannelId { get; set; } = string.Empty;

    /// <summary>The channel's name when the check was made.</summary>
    [StringLength(MAX_CHANNEL_NAME_LENGTH)] public string ChannelName { get; set; } = string.Empty;

    /// <summary>The time of day the report goes out, in the organisation's time zone.</summary>
    public TimeOnly Time { get; set; }

    /// <summary>The language of the report.</summary>
    public Language Language { get; set; } = Language.WORKSPACE_DEFAULT;

    /// <summary>The last day no more report is made for, whether it went out, was refused or was passed over; null before the first.</summary>
    public DateOnly? SettledOn { get; set; }

    /// <summary>The day the report was last begun for; null before the first.</summary>
    public DateOnly? BegunOn { get; set; }

    /// <summary>Slack's ids of the accounts in the messages of a report that has more to come.</summary>
    public string[] ReportedAccounts { get; set; } = [];

    /// <summary>Until when a process that is making the report keeps the check from others; null while none is.</summary>
    public DateTimeOffset? TakenUntil { get; set; }

    /// <summary>When the report is next tried after trouble; null without any.</summary>
    public DateTimeOffset? NextTryAt { get; set; }

    /// <summary>How many times Slack had trouble with the day's report.</summary>
    public int Failures { get; set; }

    /// <summary>Whether the last try to post a report failed.</summary>
    public bool DidLastRunFail { get; set; }

    public DailyCheckValues Values => new(Time, Language);

    /// <summary>Sets <paramref name="values" />; a time that has passed by <paramref name="calendar" /> counts from the next day.</summary>
    public void Set(DailyCheckValues values, WorkingCalendar calendar)
    {
        Language = values.Language;
        if (values.Time == Time && Id != 0)
            return;

        Time = values.Time;
        TakenUntil = null;
        if (Time <= calendar.TimeOfDay && !(SettledOn >= calendar.Today))
            SettledOn = calendar.Today;
    }

    /// <summary>Keeps the check from other processes until <paramref name="until" /> for the report of <paramref name="day" />.</summary>
    public void Take(DateOnly day, DateTimeOffset until)
    {
        TakenUntil = until;
        if (BegunOn == day)
            return;

        BegunOn = day;
        ReportedAccounts = [];
        Failures = 0;
    }

    /// <summary>Notes that no more report is made for <paramref name="day" />, because it went out or because Slack refused it.</summary>
    public void Settle(DateOnly day, bool didFail)
    {
        SettledOn = day;
        DidLastRunFail = didFail;
        ReportedAccounts = [];
        TakenUntil = null;
        NextTryAt = null;
    }

    /// <summary>Notes trouble at <paramref name="now" />, in which Slack asked for a pause of <paramref name="asked" /> if any.</summary>
    public void Postpone(DateTimeOffset now, TimeSpan? asked)
    {
        NextTryAt = now + SendingPause.After(Failures, asked);
        Failures++;
        DidLastRunFail = true;
        TakenUntil = null;
    }
}
