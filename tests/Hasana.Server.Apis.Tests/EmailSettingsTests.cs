using Hasana.Application.SignIn;
using Hasana.Infrastructure.Agents;

namespace Hasana.Server.Apis.Tests;

public sealed class EmailSettingsTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_install_with_an_SMTP_host_but_no_public_address_refuses_to_start()
    {
        await using HasanaServer server = new(postgres.SharedDatabase, builder =>
        {
            HasanaServer.WebOnly(builder);
            builder.UseSetting("Hasana:Email:SmtpHost", "smtp.alnoor.example");
            builder.UseSetting("Hasana:Email:From", "hasana@alnoor.example");
        });

        Exception refusal = Assert.ThrowsAny<Exception>(() => server.CreateClient());

        Assert.Contains("Hasana__Email__PublicUrl", refusal.ToString());
    }

    [Fact]
    public async Task An_install_with_SMTP_set_up_offers_password_reset()
    {
        await using HasanaServer server = new(postgres.SharedDatabase, builder =>
        {
            HasanaServer.WebOnly(builder);
            builder.UseSetting("Hasana:Email:SmtpHost", "smtp.alnoor.example");
            builder.UseSetting("Hasana:Email:From", "hasana@alnoor.example");
            builder.UseSetting(ConfiguredAddress.EMAIL_PUBLIC_URL_KEY, Outbox.PUBLIC_URL);
        });

        Assert.True((await server.Api<ISignInService>().GetStateAsync(Ct)).CanResetPassword);
    }
}
