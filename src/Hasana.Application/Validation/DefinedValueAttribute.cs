using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is one of its enum's named values, or none when the enum is optional.</summary>
public sealed class DefinedValueAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is null || value is Enum named && Enum.IsDefined(named.GetType(), named);
}
