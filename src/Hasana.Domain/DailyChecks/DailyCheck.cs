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

    public const int MAX_CHANNEL_NAME_LENGTH = 200;

    public long Id { get; set; }

    /// <summary>Slack's id of the channel.</summary>
    [StringLength(MAX_CHANNEL_ID_LENGTH)] public string ChannelId { get; set; } = string.Empty;

    /// <summary>The channel's name when the check was made.</summary>
    [StringLength(MAX_CHANNEL_NAME_LENGTH)] public string ChannelName { get; set; } = string.Empty;

    /// <summary>The time of day the report goes out, in the organisation's time zone.</summary>
    public TimeOnly Time { get; set; }

    /// <summary>The language of the report.</summary>
    public Language Language { get; set; } = Language.WORKSPACE_DEFAULT;

    /// <summary>The reasons the report mentions people for.</summary>
    public MentionReason Reasons { get; set; } = DailyCheckValues.FIRST_REASONS;

    /// <summary>The members of the channel the report never lists.</summary>
    public List<ChannelMember> LeftOut { get; set; } = [];

    /// <summary>Slack's names of the emoji that keep whoever has one in their status out of the report.</summary>
    public string[] LeaveEmoji { get; set; } = [];

    /// <summary>The Skip dates, of which those passed are dropped.</summary>
    public DateOnly[] SkipDates { get; set; } = [];

    /// <summary>The last day whose report went out, was refused, or was dropped with a part of it posted; null before the first.</summary>
    public DateOnly? SettledOn { get; set; }

    /// <summary>The day no report is made for because its time had passed when the check or the calendar was set, or when the day stopped being a Skip date; null for none.</summary>
    public DateOnly? PassedOverOn { get; set; }

    /// <summary>The day the report was last begun for; null before the first.</summary>
    public DateOnly? BegunOn { get; set; }

    /// <summary>Slack's ids of the accounts in the messages of a report that has more to come.</summary>
    public string[] ReportedAccounts { get; set; } = [];

    /// <summary>How many messages of the day's report were on their way to Slack when last heard of.</summary>
    public int UnansweredMessages { get; set; }

    /// <summary>Until when a process that is making the report keeps the check from others; null while none is.</summary>
    public DateTimeOffset? TakenUntil { get; set; }

    /// <summary>When the report is next tried after trouble; null without any.</summary>
    public DateTimeOffset? NextTryAt { get; set; }

    /// <summary>How many times Slack had trouble with the day's report.</summary>
    public int Failures { get; set; }

    /// <summary>Whether the last try to post a report failed, or may have lost a part of it.</summary>
    public bool DidLastRunFail { get; set; }

    /// <summary>Why the check cannot run, as last found; null while nothing is known to keep it from running.</summary>
    public DailyCheckProblem? Problem { get; private set; }

    /// <summary>Whether the workspace admins were told that the check cannot run, since it last could.</summary>
    public bool IsProblemTold { get; private set; }

    public DailyCheckValues Values => new(Time, Language, Reasons) { LeftOut = LeftOut.ToArray(), LeaveEmoji = LeaveEmoji, SkipDates = SkipDates };

    /// <summary>Sets <paramref name="values" />; a time that has passed by <paramref name="calendar" /> counts from the next day, and so does the end of a Skip date today.</summary>
    public void Set(DailyCheckValues values, WorkingCalendar calendar)
    {
        bool isSkipLifted = SkipDates.Contains(calendar.Today) && !values.SkipDates.Contains(calendar.Today);
        Language = values.Language;
        Reasons = values.Reasons;
        LeftOut = values.LeftOut.Select(member => new ChannelMember(member.AccountId, member.Name)).ToList();
        LeaveEmoji = values.LeaveEmoji.ToArray();
        SkipDates = values.SkipDates.ToArray();
        if (values.Time == Time && Id != 0 && !isSkipLifted)
            return;

        Time = values.Time;
        PassedOverOn = Time <= calendar.TimeOfDay ? calendar.Today : null;
    }

    /// <summary>Whether the report does not list the member with <paramref name="accountId" />, whose status has <paramref name="statusEmoji" />, null for none.</summary>
    public bool Skips(string accountId, string? statusEmoji) => LeftOut.Any(member => member.AccountId == accountId) || LeaveEmoji.Contains(statusEmoji);

    /// <summary>Forgets the Skip dates before <paramref name="today" />.</summary>
    public void DropPassedSkipDates(DateOnly today) => SkipDates = SkipDates.Where(date => date >= today).ToArray();

    /// <summary>Keeps the check from other processes until <paramref name="until" /> for the report of <paramref name="day" />.</summary>
    public void Take(DateOnly day, DateTimeOffset until)
    {
        TakenUntil = until;
        if (BegunOn == day)
            return;

        BegunOn = day;
        ReportedAccounts = [];
        UnansweredMessages = 0;
        Failures = 0;
    }

    /// <summary>Notes that a message about <paramref name="accountIds" /> is on its way, and keeps the check from other processes until <paramref name="until" />.</summary>
    public void NoteSending(IEnumerable<string> accountIds, DateTimeOffset until)
    {
        ReportedAccounts = [.. ReportedAccounts, .. accountIds];
        UnansweredMessages++;
        TakenUntil = until;
    }

    /// <summary>Notes that the message on its way arrived, which ends <see cref="Problem" />.</summary>
    public void NoteArrival()
    {
        UnansweredMessages--;
        EndProblem();
    }

    /// <summary>Notes that the message about <paramref name="accountIds" /> did not arrive.</summary>
    public void NoteLoss(IEnumerable<string> accountIds)
    {
        ReportedAccounts = ReportedAccounts.Except(accountIds).ToArray();
        UnansweredMessages--;
    }

    /// <summary>Notes that no more report is made for <paramref name="day" />, which failed when <paramref name="didFail" /> says so or a message of it was never answered for.</summary>
    public void Settle(DateOnly day, bool didFail)
    {
        SettledOn = day;
        DidLastRunFail = didFail || UnansweredMessages > 0;
        ReportedAccounts = [];
        UnansweredMessages = 0;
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

    /// <summary>Notes that <paramref name="problem" /> keeps the check from running.</summary>
    public void Break(DailyCheckProblem problem) => Problem = problem;

    /// <summary>Notes that the workspace admins were told of <see cref="Problem" />.</summary>
    public void NoteTold() => IsProblemTold = true;

    /// <summary>Notes what a look at the channel found without posting there: <paramref name="problem" />, or null when the check could post.</summary>
    public void NoteLook(DailyCheckProblem? problem)
    {
        if (problem is { } found)
        {
            Break(found);
            return;
        }

        if (Problem is null)
            return;

        DidLastRunFail = false;
        EndProblem();
    }

    private void EndProblem()
    {
        Problem = null;
        IsProblemTold = false;
    }
}
