using Hasana.Application.HomePages;
using Hasana.Domain.Calendar;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Recent activity in words.</summary>
public static class RecentActivityText
{
    /// <summary>What was done, without who did it, such as "completed Sketch the hero" or, of several things in one line, "completed 6 tasks"; dates are as read today by <paramref name="calendar" />.</summary>
    public static RenderFragment RecentActivityWords(this IStringLocalizer<Strings> localizer, RecentActivityItem item, WorkingCalendar? calendar)
    {
        if (item.Count > 1)
            return builder => builder.AddContent(0, localizer[$"RecentActivityRepeats{item.Kind}".PluralKey(item.Count), item.Count]);

        string key = $"{nameof(RecentActivityKind)}{item.Kind}";
        LinkedText name = new(item.Name, item.TaskId is { } taskId ? Home.PathOf(taskId) : item.Path!);
        return item switch
        {
            { Kind: RecentActivityKind.StatusUpdatePosted } => localizer.WithUserText(key, item.UpdateTitle!, name, localizer.Name(item.Status!.Value)),
            { GoalStatus: { } status } => localizer.WithUserText(key, name, localizer.Name(status)),
            { From: { } from, To: { } to } => localizer.WithUserText(key, name, localizer.ShortDate(from, calendar), localizer.ShortDate(to, calendar)),
            _ => localizer.WithUserText(key, name),
        };
    }
}
