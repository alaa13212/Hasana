using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;

namespace Hasana.Server.Apis.Tests;

/// <summary>Omar's emailed and copied password reset links, each taking the place of the other.</summary>
public sealed class ReplacedResetLinkTests(PostgresContainer postgres) : OmarAccessTestsBase(postgres)
{
    private protected override ServerKind Kind => ServerKind.WebWithEmail;

    [Fact]
    public async Task An_emailed_link_replaces_a_copied_one_and_outlasts_the_role_of_the_admin_who_copied_that()
    {
        TestWorkspace.Member noor = await Workspace.AddAdminAsync("Noor Saleh");
        CopiedPasswordResetLink copied = await CopyAsync(noor, Omar.Id);

        await Server.RequestPasswordResetAsync(Omar.Email);

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPasswordResetLink, () => ResetAsync(copied.Token));
        await PeopleAs(Huda).RemoveWorkspaceAdminAsync(noor.Id, Ct);
        await ResetAsync(Server.Outbox.LastTokenTo(Omar.Email));
    }

    [Fact]
    public async Task A_copied_link_replaces_an_emailed_one()
    {
        await Server.RequestPasswordResetAsync(Omar.Email);

        CopiedPasswordResetLink copied = await CopyAsync(Huda, Omar.Id);

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPasswordResetLink, () => ResetAsync(Server.Outbox.LastTokenTo(Omar.Email)));
        await ResetAsync(copied.Token);
    }
}
