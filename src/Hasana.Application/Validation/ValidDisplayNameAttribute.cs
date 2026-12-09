using Hasana.Application.Refusals;
using Hasana.Domain.Names;

namespace Hasana.Application.Validation;

/// <summary>The answer is a name that is not blank and fits <see cref="DisplayName.MAX_LENGTH" />.</summary>
public sealed class ValidDisplayNameAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is string name && DisplayName.IsValid(name);
}
