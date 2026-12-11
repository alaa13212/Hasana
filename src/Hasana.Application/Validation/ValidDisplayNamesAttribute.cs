using Hasana.Application.Refusals;
using Hasana.Domain.Names;

namespace Hasana.Application.Validation;

/// <summary>The answer is a list of names that are each valid display names.</summary>
public sealed class ValidDisplayNamesAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is IEnumerable<string> names && names.All(DisplayName.IsValid);
}
