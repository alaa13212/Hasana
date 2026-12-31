using System.Globalization;
using System.Resources;
using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Infrastructure.DailyRoutines;

namespace Hasana.Infrastructure.Inbox;

internal sealed class NoticeWriter : INoticeWriter
{
    private const string MENTION_PLACE_PREFIX = "In";
    private const string REFUSED_SUFFIX = "WithRefused";
    private const string PROJECT_SUFFIX = "OnProject";
    private const string NAMED_SUFFIX = "Named";
    private const string PRIVATE_SUFFIX = "Private";
    private const string HIDDEN_SUFFIX = "Hidden";
    private const string ORGANISATION_SUFFIX = "OfOrganisation";
    private const string RULE_KEY = "ARule";
    private const string NAMED_RULE_KEY = "NamedRule";
    private const string PROJECT_RULES_KEY = "RulesOfProject";
    private const string INTAKE_RULES_KEY = "RulesOfIntake";
    private const string INTAKE_SUFFIX = "OfIntake";
    private const string MINE_SUFFIX = "OfMine";
    private const string CHANGE_SUFFIX = "Instead";
    private const string TO_SELF_SUFFIX = "ToSelf";
    private const string TO_TEAM_SUFFIX = "ToTeam";
    private const string GROUP_PREFIX = "Group";
    private const string OTHERS_SUFFIX = "AndOthers";
    private const string OUTSIDE_KEY = "Outside";
    private const string OUTSIDE_REQUESTS_KEY = "GroupOutsideRequests";
    private const string GIVERS_KEY = "Givers";
    private const string EXPECTED_KEY = "Expected";
    private const string PLACE_KEY = "DeliverableNumber";
    private const string MISSING_SUFFIX = "WithMissing";
    private const string OPEN_KEY = "OpenInHasana";
    private const string MORE_KEY = "MoreAboutTask";
    private const string ROUTINE_KEY = "DailyRoutineLeft";
    private const string NEW_KEY = "NewInInbox";
    private const string SEPARATOR_KEY = "ListSeparator";

    private static readonly ResourceManager STRINGS = new(typeof(NoticeStrings));

    public string Write(NoticeWording wording, Language language)
    {
        CultureInfo culture = language.CreateCulture();
        string key = wording.MentionedIn is null or MentionPlace.Comment ? wording.Kind.ToString() : wording.Kind + MENTION_PLACE_PREFIX + wording.MentionedIn;
        if (wording.RefusedItems is not null)
            key += REFUSED_SUFFIX;

        key += wording.GoalResult;
        if (wording is { Kind: NoticeKind.FileInfected, Task: null })
            key += PROJECT_SUFFIX;

        if (wording.IsVerdictChange)
            key += CHANGE_SUFFIX;

        if (wording.IsOfMyRule)
            key += MINE_SUFFIX;

        if (wording.IsGivenToActor)
            key += TO_SELF_SUFFIX;

        if (wording is { Kind: NoticeKind.TaskGivenAway, GivenTo: null })
            key += TO_TEAM_SUFFIX;

        if (wording is { Kind: NoticeKind.TaskCompleted, MissingExpected.Count: > 0 })
            key += MISSING_SUFFIX;

        if (wording is { IsPrivate: true, AccessKind: null })
            return string.Format(culture, TemplateOf(key + HIDDEN_SUFFIX, culture), ActorOf(wording, culture), wording.Team.Isolated());

        if (wording is { Kind: NoticeKind.RuleStopped or NoticeKind.RuleSkipsAction, Project: null, IsOfMyRule: false })
            key += INTAKE_SUFFIX;

        return string.Format(culture, TemplateOf(key, culture), ActorOf(wording, culture), wording.Task.Isolated(), wording.Team.Isolated(), wording.Client.Isolated(), wording.File.Isolated(), wording.RefusedItems, wording.MappingRows, ItemOf(wording, culture), wording.Rule.Isolated(), wording.GivenTo.Isolated(), ExpectedOf(wording, culture).Isolated(), MissingOf(wording, culture));
    }

    public string WriteGroup(GroupWording wording, Language language)
    {
        CultureInfo culture = language.CreateCulture();
        if (wording.OutsideForm is not null)
            return string.Format(culture, TemplateOf(OUTSIDE_REQUESTS_KEY + wording.Count.PluralForm(), culture), wording.Count, wording.OutsideForm.Isolated());

        string actor = wording switch
        {
            { ActorKind: ActorKind.Rule, Actor.Length: 0 } => TemplateOf(RULE_KEY, culture),
            { ActorKind: ActorKind.Rule } => string.Format(culture, TemplateOf(wording.IsOfIntakeRules ? INTAKE_RULES_KEY : PROJECT_RULES_KEY, culture), wording.Actor.Isolated()),
            { ActorKind: ActorKind.Outside } => TemplateOf(OUTSIDE_KEY, culture),
            _ => wording.Actor.Isolated(),
        };
        return string.Format(culture, TemplateOf(GROUP_PREFIX + wording.Kind + wording.Count.PluralForm(), culture), actor, wording.Count, wording.Team.Isolated());
    }

    public string WriteMore(int count, Language language)
    {
        CultureInfo culture = language.CreateCulture();
        return string.Format(culture, TemplateOf(MORE_KEY + count.PluralForm(), culture), count);
    }

    public string WriteHeading(DeliverableHeading heading, Language language)
    {
        CultureInfo culture = language.CreateCulture();
        return heading.IsByPlace ? string.Format(culture, TemplateOf(PLACE_KEY, culture), heading.Number) : heading.Numbered(NameOf(heading.GoesBy, culture));
    }

    public MessageText WriteDailyRoutine(DailyRoutineLeft left)
    {
        CultureInfo culture = left.Language.CreateCulture();
        string steps = string.Join(TemplateOf(SEPARATOR_KEY, culture), left.Steps.Select(step => TemplateOf(nameof(DailyRoutineStep) + step, culture)));
        string? news = left.NewCount == 0 ? null : string.Format(culture, TemplateOf(NEW_KEY + left.NewCount.PluralForm(), culture), left.NewCount);
        return new MessageText(string.Format(culture, TemplateOf(ROUTINE_KEY, culture), left.Deadline.ToTimeOfDay(), steps), string.Empty) { News = news };
    }

    public string WriteOpen(Language language) => TemplateOf(OPEN_KEY, language.CreateCulture());

    /// <summary>The isolated name of who produced a notice, a Rule's in the words for one, or the words for a Rule that is not named or for someone outside, or the isolated names of those who gave Appreciations.</summary>
    private static string ActorOf(NoticeWording wording, CultureInfo culture) => wording switch
    {
        { Givers: { } givers } => GiversOf(givers, culture),
        { ActorKind: ActorKind.Rule, Actor.Length: 0 } => TemplateOf(RULE_KEY, culture),
        { ActorKind: ActorKind.Rule } => string.Format(culture, TemplateOf(NAMED_RULE_KEY, culture), wording.Actor.Isolated()),
        { ActorKind: ActorKind.Outside } => TemplateOf(OUTSIDE_KEY, culture),
        _ => wording.Actor.Isolated(),
    };

    /// <summary>The isolated names of <paramref name="givers" />, with a count of those it leaves unnamed.</summary>
    private static string GiversOf(NamesAndOthers givers, CultureInfo culture)
    {
        string[] names = givers.Names.Select(name => name.Isolated()).ToArray();
        return givers.Others > 0 ? string.Format(culture, TemplateOf(GIVERS_KEY + OTHERS_SUFFIX + givers.Others.PluralForm(), culture), names[0], names[1], givers.Others) : ListOf(names, culture);
    }

    /// <summary>The isolated <paramref name="names" /> as one line.</summary>
    private static string ListOf(string[] names, CultureInfo culture) => names.Length switch
    {
        0 => string.Empty,
        1 => names[0],
        <= NamesAndOthers.MOST_NAMED => string.Format(culture, TemplateOf(GIVERS_KEY + names.Length.PluralForm(), culture), names.Cast<object>().ToArray()),
        _ => string.Join(TemplateOf(SEPARATOR_KEY, culture), names),
    };

    /// <summary>The item a notice names: for an Access request its kind with its name, or as a private item of its owning team or of the Organisation; otherwise the isolated project name.</summary>
    private static string ItemOf(NoticeWording wording, CultureInfo culture)
    {
        if (wording.AccessKind is not { } kind)
            return wording.Project.Isolated();

        string suffix = wording switch
        {
            { Project: not null } => NAMED_SUFFIX,
            { Team: not null } => PRIVATE_SUFFIX,
            _ => PRIVATE_SUFFIX + ORGANISATION_SUFFIX,
        };
        return string.Format(culture, TemplateOf(kind + suffix, culture), (wording.Project ?? wording.Team).Isolated());
    }

    /// <summary>What the Expected deliverable of a notice goes by, in words when it has no name of its own; null for a notice about none.</summary>
    private static string? ExpectedOf(NoticeWording wording, CultureInfo culture) =>
        wording.Expected is { } expected ? NameOf(expected, culture) : null;

    /// <summary>What the missing Expected deliverables of a notice go by, isolated and in one line; empty for none.</summary>
    private static string MissingOf(NoticeWording wording, CultureInfo culture) => ListOf(wording.MissingExpected.Select(name => NameOf(name, culture).Isolated()).ToArray(), culture);

    private static string NameOf(ExpectedDeliverableName expected, CultureInfo culture) => expected.Name ?? TemplateOf(EXPECTED_KEY + expected.Carries, culture);

    private static string TemplateOf(string key, CultureInfo culture) => STRINGS.GetString(key, culture) ?? throw new InvalidOperationException($"NoticeStrings has no {key}.");
}
