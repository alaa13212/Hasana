using Hasana.Application.People;
using Hasana.Domain.People;

namespace Hasana.Application.Reviews;

/// <summary>A person who declined to review a deliverable's round, with the reason they gave.</summary>
public sealed record ReviewDeclineView(PersonSummary Person, string Reason)
{
    /// <summary>The view of <paramref name="person" /> declining for <paramref name="reason" />.</summary>
    public static ReviewDeclineView From(Person person, string reason) => new(PersonSummary.From(person), reason);

    /// <summary>The view of the reader, <paramref name="person" />, declining for <paramref name="reason" />.</summary>
    public static ReviewDeclineView By(PersonSummary person, string reason) => new(person, reason);
}
