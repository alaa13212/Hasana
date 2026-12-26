using Hasana.Application.HomePages;
using Hasana.Application.People;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Recent activity in plain words.</summary>
public static class RecentActivityText
{
    /// <summary>What was done of the several things in the line <paramref name="item" />, such as "completed 6 tasks".</summary>
    public static string RepeatsWords(this IStringLocalizer<Strings> localizer, RecentActivityItem item) => localizer[$"RecentActivityRepeats{item.Kind}".PluralKey(item.Count), item.Count];

    /// <summary>What the button that opens the line <paramref name="item" /> is called: who did what, in which project.</summary>
    public static string RepeatsButtonWords(this IStringLocalizer<Strings> localizer, RecentActivityItem item)
    {
        string words = $"{localizer.ActorWords(item.Actor)} {localizer.RepeatsWords(item)}";
        if (item.ProjectName is { } project)
            words += $" {localizer["RecentActivityInProject", project.Isolated()]}";

        return localizer["RecentActivityRepeats", words.Isolated()];
    }

    private static string ActorWords(this IStringLocalizer<Strings> localizer, ActorSummary actor) => actor switch
    {
        { Kind: ActorKind.Rule, IsNamed: false } => localizer["ARule"],
        { Kind: ActorKind.Outside } => localizer["SomeoneOutside"],
        { IsNamed: false } => localizer["FormerAsanaUser"],
        { Kind: ActorKind.Rule } => localizer["RuleQuoted", actor.Name.Isolated()],
        _ => actor.Name.Isolated(),
    };
}
