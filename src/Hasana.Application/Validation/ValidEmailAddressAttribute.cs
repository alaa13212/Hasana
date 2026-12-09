using Hasana.Application.Refusals;
using Hasana.Domain.People;

namespace Hasana.Application.Validation;

/// <summary>The answer is a single bare email address, such as huda@example.com.</summary>
public sealed class ValidEmailAddressAttribute() : RefusalAttributeBase(Refusal.InvalidEmail)
{
    public override bool IsValid(object? value) => value is string email && EmailAddress.IsValid(email);
}
