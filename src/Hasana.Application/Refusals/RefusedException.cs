namespace Hasana.Application.Refusals;

/// <summary>A request Hasana refuses for a reason the person can act on.</summary>
public sealed class RefusedException(Refusal reason) : Exception($"Refused: {reason}.")
{
    public Refusal Reason { get; } = reason;
}
