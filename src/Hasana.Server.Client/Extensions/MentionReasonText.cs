using Hasana.Domain.DailyChecks;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Words the reasons for which a Daily check mentions people.</summary>
public static class MentionReasonText
{
    /// <summary>Every reason, in the order they are listed.</summary>
    public static readonly IReadOnlyList<MentionReason> REASONS = [MentionReason.NoDailyUpdate, MentionReason.NoFutureDue, MentionReason.Overdue];

    /// <summary>Whom a report with <paramref name="reasons" /> mentions.</summary>
    public static string MentionsFor(this IStringLocalizer<Strings> localizer, MentionReason reasons) => reasons == MentionReason.None
        ? localizer["MentionsNobody"]
        : localizer["MentionsFor", localizer.ListOfWords(REASONS.Where(reason => reasons.HasFlag(reason)).Select(reason => localizer.Name(reason).ToString())).Value];
}
