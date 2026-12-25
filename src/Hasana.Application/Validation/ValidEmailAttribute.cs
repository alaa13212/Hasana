using Hasana.Application.Refusals;
using Hasana.Domain.People;

namespace Hasana.Application.Validation;

/// <summary>The answer is an email <see cref="EmailAddress.IsValid" /> accepts.</summary>
public sealed class ValidEmailAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is string email && EmailAddress.IsValid(email);
}
