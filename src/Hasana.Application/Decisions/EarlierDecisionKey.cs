using System.Globalization;

namespace Hasana.Application.Decisions;

/// <summary>Tells an earlier decision apart from the others a Recorded decision may supersede: a Recorded decision or a task's Decision, by its id.</summary>
public readonly record struct EarlierDecisionKey(bool IsRequest, long Id)
{
    /// <summary>The key of the Recorded decision with <paramref name="id" />.</summary>
    public static EarlierDecisionKey OfDecision(long id) => new(false, id);

    /// <summary>The key of the Decision of the request with <paramref name="id" />.</summary>
    public static EarlierDecisionKey OfRequest(long id) => new(true, id);

    /// <summary>The key as an element id takes it, such as <c>decision-5</c> or <c>request-3</c>.</summary>
    public override string ToString() => (IsRequest ? "request-" : "decision-") + Id.ToString(CultureInfo.InvariantCulture);
}
