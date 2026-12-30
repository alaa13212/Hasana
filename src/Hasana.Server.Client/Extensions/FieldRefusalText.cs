using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Words for why an answer of a form is refused.</summary>
public static class FieldRefusalText
{
    /// <summary>Why an answer is refused, with the name that breaks the rule when its words say it.</summary>
    public static LocalizedString Words(this IStringLocalizer<Strings> localizer, FieldRefusal refusal) => refusal is { Refusal: Refusal.DuplicateFieldOption, Name: { } name }
        ? localizer["RefusalDuplicateFieldOptionNamed", name.Isolated()]
        : localizer[EnumStringExtensions.KeyOf(refusal.Refusal)];
}
