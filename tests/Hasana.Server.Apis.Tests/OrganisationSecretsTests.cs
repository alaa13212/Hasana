using System.Security.Cryptography;
using Hasana.Domain.People;
using Hasana.Infrastructure.Secrets;
using Microsoft.Extensions.Configuration;

namespace Hasana.Server.Apis.Tests;

public sealed class OrganisationSecretsTests
{
    [Fact]
    public void A_secret_opens_in_the_place_it_was_sealed_for_and_in_no_other()
    {
        OrganisationSecrets secrets = new(new ConfigurationBuilder()
            .AddInMemoryCollection([new(OrganisationSecrets.KEY_SETTING, HasanaServer.SECRET_KEY)]).Build());
        SecretPlace[] places =
        [
            SecretPlace.ASANA_TOKEN,
            SecretPlace.GITHUB_PRIVATE_KEY,
            SecretPlace.GITHUB_WEBHOOK_SECRET,
            SecretPlace.PROVIDER_CLIENT_SECRET,
            SecretPlace.PUSH_PRIVATE_KEY,
            SecretPlace.SLACK_CLIENT_SECRET,
            SecretPlace.SLACK_TOKEN,
            SecretPlace.TURNSTILE_SECRET,
            SecretPlace.AuthenticatorOf(new Person { Id = 1 }),
            SecretPlace.AuthenticatorOf(new Person { Id = 2 }),
            SecretPlace.ProviderTokenOfCode("a"),
            SecretPlace.ProviderTokenOfCode("b"),
            SecretPlace.ProviderTokenOfConnection("a"),
            SecretPlace.ProviderTokenOfConnection("b"),
            SecretPlace.TokenGivenFor("a"),
            SecretPlace.TokenGivenFor("b"),
        ];

        foreach (SecretPlace place in places)
        {
            string encrypted = secrets.Encrypt("the secret", place);

            Assert.Equal("the secret", secrets.Decrypt(encrypted, place));
            Assert.All(places.Where(other => other != place), other => Assert.ThrowsAny<CryptographicException>(() => secrets.Decrypt(encrypted, other)));
        }
    }
}
