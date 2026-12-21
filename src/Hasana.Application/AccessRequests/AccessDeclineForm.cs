using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.AccessRequests;

namespace Hasana.Application.AccessRequests;

/// <summary>What declining an Access request asks: the request and why, which may be left empty.</summary>
public sealed class AccessDeclineForm
{
    public long RequestId { get; set; }

    [MaxTextLength(Refusal.DeclineReasonTooLong, AccessRequest.MAX_REASON_LENGTH)]
    public string Reason { get; set; } = string.Empty;
}
