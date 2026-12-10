using Hasana.Domain.People;

namespace Hasana.Domain.Tests;

public sealed class PersonTests
{
    [Theory]
    [InlineData(true, true, true, false, true)]
    [InlineData(false, true, true, false, false)]
    [InlineData(true, false, true, false, false)]
    [InlineData(true, true, false, false, false)]
    [InlineData(true, true, true, true, false)]
    public void A_person_must_add_a_code_only_when_codes_are_required_and_their_password_account_has_none(
        bool isRequired, bool isPasswordSignInOn, bool hasPasswordAccount, bool hasCode, bool shouldAdd)
    {
        Person person = new()
        {
            PasswordHash = hasPasswordAccount ? "hash" : null,
            EncryptedAuthenticatorSecret = hasCode ? "sealed" : null,
        };

        Assert.Equal(shouldAdd, person.MustAddAuthenticatorCode(isRequired, isPasswordSignInOn));
    }
}
