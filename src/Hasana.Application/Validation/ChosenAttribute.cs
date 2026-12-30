using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is something picked from a list, not left empty.</summary>
/// <param name="refusal">What an empty answer is refused for.</param>
/// <param name="gone">What an answer is refused for that names something no longer there.</param>
public sealed class ChosenAttribute(Refusal refusal, Refusal gone) : RefusalAttributeBase(refusal)
{
    public ChosenAttribute(Refusal refusal) : this(refusal, refusal)
    {
    }

    public override bool IsValid(object? value) => value is not null;

    public override bool IsAbout(Refusal refusal) => refusal == gone || base.IsAbout(refusal);
}
