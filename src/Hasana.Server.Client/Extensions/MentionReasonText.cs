using Hasana.Domain.DailyChecks;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Words the reasons for which a Daily check mentions people.</summary>
public static class MentionReasonText
{
    /// <summary>Whom a report with <paramref name="reasons" /> mentions.</summary>
    public static string MentionsFor(this IStringLocalizer<Strings> localizer, MentionReason reasons) => reasons == MentionReason.None
        ? localizer["MentionsNobody"]
        : localizer["MentionsFor", localizer.ListOfWords(MentionReasons.In(reasons).Select(reason => localizer.Name(reason).ToString())).Value];
}
