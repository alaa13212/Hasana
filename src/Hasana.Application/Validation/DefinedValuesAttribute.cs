using System.Collections;
using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>Every entry of a list is one of its enum's named values.</summary>
public sealed class DefinedValuesAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is IEnumerable values && values.Cast<Enum>().All(named => Enum.IsDefined(named.GetType(), named));
}
