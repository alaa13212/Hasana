using Hasana.Application.Refusals;
using Hasana.Domain.Names;

namespace Hasana.Application.Validation;

/// <summary>The answer is a name <see cref="DisplayName.IsValid" /> accepts.</summary>
public sealed class ValidDisplayNameAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is string name && DisplayName.IsValid(name);
}
