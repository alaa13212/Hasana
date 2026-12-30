using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>No answer passes while the condition of the rule holds.</summary>
public sealed class RefusedWhileAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => false;
}
