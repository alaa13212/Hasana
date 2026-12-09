using Hasana.Application.Refusals;
using Hasana.Application.SignIn;

namespace Hasana.Application.Validation;

/// <summary>The answer is a password of at least <see cref="PasswordRule.MIN_LENGTH" /> characters.</summary>
public sealed class LongEnoughPasswordAttribute() : RefusalAttributeBase(Refusal.ShortPassword)
{
    public override bool IsValid(object? value) => value is string password && PasswordRule.IsLongEnough(password);
}
