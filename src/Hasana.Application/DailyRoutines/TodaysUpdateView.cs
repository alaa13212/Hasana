using Hasana.Domain.DailyRoutines;

namespace Hasana.Application.DailyRoutines;

/// <summary>A person's own update of <paramref name="Day" />, today in the organisation's time zone.</summary>
/// <param name="Text">The text as saved, or the one to begin from while none is; empty when there is nothing to show.</param>
/// <param name="BeginsIn">How long it is until it can be written; null when it is not to come today.</param>
public sealed record TodaysUpdateView(DateOnly Day, TodaysUpdatePhase Phase, string Text = "", TimeSpan? BeginsIn = null)
{
    /// <summary>Whether the person saved a text today.</summary>
    public bool IsSaved => Phase is TodaysUpdatePhase.Saved or TodaysUpdatePhase.ReadOnly;

    /// <summary>The text the person saved today; null when there is none.</summary>
    public string? SavedText => IsSaved ? Text : null;

    /// <summary>Whether the person may save a text now.</summary>
    public bool CanWrite => Phase is TodaysUpdatePhase.ToWrite or TodaysUpdatePhase.Saved;

    /// <summary>Nothing to write on <paramref name="day" />, unless its routine begins after <paramref name="wait" />.</summary>
    public static TodaysUpdateView None(DateOnly day, TimeSpan? wait = null) => new(day, TodaysUpdatePhase.None, BeginsIn: wait);

    /// <summary>Nothing to write on <paramref name="day" />, whose routine was skipped.</summary>
    public static TodaysUpdateView Skipped(DateOnly day) => new(day, TodaysUpdatePhase.Skipped);

    /// <summary>The update of <paramref name="day" /> still to be written, begun from <paramref name="taskNames" />.</summary>
    public static TodaysUpdateView ToWrite(DateOnly day, IEnumerable<string> taskNames) => new(day, TodaysUpdatePhase.ToWrite, TodaysUpdate.Begin(taskNames));

    /// <summary>The saved <paramref name="update" />, which the person may still change.</summary>
    public static TodaysUpdateView Saved(TodaysUpdate update) => new(update.Day, TodaysUpdatePhase.Saved, update.Text);

    /// <summary>The saved <paramref name="update" />, which the person can only read, unless its routine begins after <paramref name="wait" />.</summary>
    public static TodaysUpdateView ReadOnly(TodaysUpdate update, TimeSpan? wait = null) => new(update.Day, TodaysUpdatePhase.ReadOnly, update.Text, wait);
}
