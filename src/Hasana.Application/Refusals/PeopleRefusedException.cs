namespace Hasana.Application.Refusals;

/// <summary>Something refused for the people it is asked of, whom it names.</summary>
public sealed class PeopleRefusedException(PeopleRefusal refusal) : RefusedException(refusal.Reason)
{
    public PeopleRefusal Refusal { get; } = refusal;

    public override string Details => $"Refused for: {string.Join(", ", Refusal.Names)}.";
}
