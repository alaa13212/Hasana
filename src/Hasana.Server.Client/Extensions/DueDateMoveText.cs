using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Writes how a Due date moved.</summary>
internal static class DueDateMoveText
{
    /// <summary>Between which days <paramref name="move" /> took the Due date, as read today by <paramref name="calendar" />; whole while the calendar is null, still being read.</summary>
    public static string DueDateMoved(this IStringLocalizer<Strings> localizer, DateMove move, WorkingCalendar? calendar) => move switch
    {
        { From: { } from, To: { } to } => localizer["DueDateMoved", localizer.ShortDate(from, calendar), localizer.ShortDate(to, calendar)],
        { From: { } from } => localizer["DueDateMovedToNone", localizer.ShortDate(from, calendar)],
        { To: { } to } => localizer["DueDateMovedFromNone", localizer.ShortDate(to, calendar)],
        _ => string.Empty,
    };
}
