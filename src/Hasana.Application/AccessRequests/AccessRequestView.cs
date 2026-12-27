using Hasana.Application.People;
using Hasana.Domain.AccessRequests;

namespace Hasana.Application.AccessRequests;

/// <summary>Where an Access request an Inbox item is about stands: who answered it and, when declined, why.</summary>
public sealed record AccessRequestView(long Id, AccessRequestState State, PersonSummary? AnsweredBy, string? Reason)
{
    /// <summary>The view once <paramref name="answerer" /> granted the request.</summary>
    public AccessRequestView GrantedBy(PersonSummary? answerer) => this with { State = AccessRequestState.Granted, AnsweredBy = answerer };

    /// <summary>The view once <paramref name="answerer" /> declined the request for <paramref name="reason" />, which may be empty.</summary>
    public AccessRequestView DeclinedBy(PersonSummary? answerer, string reason) =>
        this with { State = AccessRequestState.Declined, AnsweredBy = answerer, Reason = reason.Trim() is { Length: > 0 } given ? given : null };

    /// <summary>The view of <paramref name="request" />, whose answerer is loaded.</summary>
    public static AccessRequestView From(AccessRequest request) =>
        new(request.Id, request.State, request.AnsweredBy is { } answerer ? PersonSummary.From(answerer) : null, request.Reason);
}
