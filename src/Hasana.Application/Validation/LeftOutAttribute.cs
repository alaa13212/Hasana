using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>There is no answer.</summary>
public sealed class LeftOutAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is null;
}
