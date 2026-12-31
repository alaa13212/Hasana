using Hasana.Application.Refusals;
using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Extensions;

internal static class KindDenialExtensions
{
    /// <summary>The <see cref="Refusal" /> that <paramref name="denial" /> stands for.</summary>
    public static Refusal ToRefusal(this KindDenial denial) => denial switch
    {
        KindDenial.MissingLink => Refusal.MissingDeliverableLink,
        KindDenial.NotAWebAddress => Refusal.InvalidDeliverableLink,
        KindDenial.OtherHost => Refusal.DeliverableLinkWrongHost,
        KindDenial.MissingPullRequest => Refusal.InvalidPullRequestAddress,
        KindDenial.LinkNotCarried or KindDenial.PullRequestNotCarried => Refusal.DeliverableKindCarriesOther,
        _ => throw new ArgumentOutOfRangeException(nameof(denial)),
    };
}
