using Hasana.Application.People;
using Hasana.Domain.AccessRequests;

namespace Hasana.Application.AccessRequests;

/// <summary>Where an Access request an Inbox item is about stands: who answered it and, when declined, why.</summary>
public sealed record AccessRequestView(long Id, AccessRequestState State, PersonSummary? AnsweredBy, string? Reason)
{
    /// <summary>The view of <paramref name="request" />, whose answerer is loaded.</summary>
    public static AccessRequestView From(AccessRequest request) =>
        new(request.Id, request.State, request.AnsweredBy is { } answerer ? PersonSummary.From(answerer) : null, request.Reason);
}
