namespace Hasana.Application.Refusals;

/// <summary>A request Hasana refuses for a reason the person can act on.</summary>
public class RefusedException(Refusal reason) : Exception
{
    public Refusal Reason { get; } = reason;

    /// <summary>What was refused beside the reason, in English; empty when the reason says it all.</summary>
    public virtual string Details => string.Empty;

    public override string Message => $"Refused: {Reason}. {Details}".TrimEnd();
}
