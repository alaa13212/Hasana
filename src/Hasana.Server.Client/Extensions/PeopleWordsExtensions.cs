using Hasana.Application.People;
using Hasana.Application.Refusals;

using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Words that name the people something cannot be asked of.</summary>
public static class PeopleWordsExtensions
{
    /// <summary>Why something was <paramref name="refused" />, with the names of the people it was refused for when it says them.</summary>
    public static LocalizedString Words(this IStringLocalizer<Strings> localizer, RefusedException refused) => refused is PeopleRefusedException { Refusal: { } people }
        ? localizer[$"{EnumStringExtensions.KeyOf(people.Reason)}Named", localizer.ListOf(people.Names)]
        : localizer[EnumStringExtensions.KeyOf(refused.Reason)];

    /// <summary>Tells that <paramref name="people" />, each a Required reviewer, can no longer review.</summary>
    public static LocalizedString UnableRequired(this IStringLocalizer<Strings> localizer, IEnumerable<PersonSummary> people) =>
        localizer["RequiredCannotReview", localizer.ListOf(people.Select(person => person.Name))];

    /// <summary>Tells that <paramref name="people" /> can no longer review and are not asked again.</summary>
    public static LocalizedString LeftOut(this IStringLocalizer<Strings> localizer, IEnumerable<PersonSummary> people) =>
        localizer["ReviewersLeftOut", localizer.ListOf(people.Select(person => person.Name))];
}
