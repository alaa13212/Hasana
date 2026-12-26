using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.Turnstile;
using Hasana.Domain.Inbox;
using Hasana.Domain.Organisations;
using Hasana.Domain.Turnstile;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Server.Apis.Tests;

/// <summary>Cloudflare Turnstile on Public forms, from the keys a workspace admin enters to the check of each sending.</summary>
[Collection<OrganisationTests>]
public sealed class PublicFormRobotCheckTests(PostgresContainer postgres) : PublicFormTestsBase(postgres)
{
    private HasanaSession Server => Cast.Workspace.Server;

    private FakeTurnstile Cloudflare => Server.Turnstile;

    [Fact]
    public async Task Only_a_workspace_admin_reads_enters_or_removes_the_keys()
    {
        ITurnstileService member = Keys(Cast.Lina);

        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => member.GetSettingsAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => member.SaveKeysAsync(KeysForm(), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => member.RemoveKeysAsync(Ct));

        Assert.Empty(Cloudflare.Asked);
    }

    [Fact]
    public async Task Keys_Cloudflare_accepts_are_saved_with_the_secret_encrypted()
    {
        TurnstileSettings saved = await SaveKeysAsync();

        Assert.Equal(new TurnstileSettings(FakeTurnstile.SITE_KEY, TurnstileKeyState.Accepted), saved);
        Assert.Equal(saved, await Keys().GetSettingsAsync(Ct));
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.DoesNotContain(FakeTurnstile.SECRET, (await db.TurnstileKeys.SingleAsync(Ct)).EncryptedSecret);
    }

    [Fact]
    public async Task A_secret_Cloudflare_rejects_and_missing_keys_are_refused_and_those_before_stay()
    {
        await SaveKeysAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.TurnstileKeysRefused, () => Keys().SaveKeysAsync(new TurnstileKeysForm { SiteKey = "another", Secret = "wrong" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingTurnstileSiteKey, () => Keys().SaveKeysAsync(new TurnstileKeysForm { Secret = FakeTurnstile.SECRET }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingTurnstileSecret, () => Keys().SaveKeysAsync(new TurnstileKeysForm { SiteKey = "another" }, Ct));

        Assert.Equal(new TurnstileSettings(FakeTurnstile.SITE_KEY, TurnstileKeyState.Accepted), await Keys().GetSettingsAsync(Ct));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Keys_are_saved_unchecked_while_Cloudflare_cannot_be_reached_until_a_sending_shows_what_it_says_of_them(bool isSilent)
    {
        (Cloudflare.IsSilent, Cloudflare.IsDown) = (isSilent, !isSilent);

        Assert.Equal(TurnstileKeyState.Unchecked, (await SaveKeysAsync()).State);

        (Cloudflare.IsSilent, Cloudflare.IsDown) = (false, false);
        await SendCheckedAsync(await OpenToAnyoneAsync());
        Assert.Equal(TurnstileKeyState.Accepted, (await Keys().GetSettingsAsync(Ct)).State);
    }

    [Fact]
    public async Task Keys_whose_site_key_no_browser_checked_are_unchecked_until_a_visitor_passes()
    {
        TurnstileKeysForm form = KeysForm();
        form.IsSiteKeyChecked = false;
        Assert.Equal(TurnstileKeyState.Unchecked, (await Keys().SaveKeysAsync(form, Ct)).State);
        long id = await OpenToAnyoneAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.RobotCheckNotPassed, () => SendCheckedAsync(id, "made up"));
        Assert.Equal(TurnstileKeyState.Unchecked, (await Keys().GetSettingsAsync(Ct)).State);

        await SendCheckedAsync(id);
        Assert.Equal(TurnstileKeyState.Accepted, (await Keys().GetSettingsAsync(Ct)).State);
    }

    [Fact]
    public async Task A_secret_that_cannot_be_read_any_more_is_told_until_the_keys_are_entered_again()
    {
        await SaveKeysAsync();
        long id = await OpenToAnyoneAsync();
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
            await db.TurnstileKeys.ExecuteUpdateAsync(keys => keys.SetProperty(key => key.EncryptedSecret, $"v1:{Convert.ToBase64String(new byte[64])}"), Ct);

        Assert.False((await Keys().GetSettingsAsync(Ct)).IsSecretReadable);
        await TestWorkspace.AssertRefusedAsync(Refusal.RobotCheckUnreachable, () => SendCheckedAsync(id));

        Assert.True((await SaveKeysAsync()).IsSecretReadable);
        Assert.True((await Keys().GetSettingsAsync(Ct)).IsSecretReadable);
    }

    // ReSharper disable AccessToDisposedClosure -- the server writes to the log only within the test.
    [Fact]
    public async Task An_answer_that_is_no_verdict_is_logged_with_its_status()
    {
        using ServerLog log = new(LogLevel.Warning);
        await Cast.DisposeAsync();
        Use(await ArtTeamCast.StartAsync(Postgres, builder => builder.ConfigureLogging(logging => logging.AddProvider(log))));
        Cloudflare.IsDown = true;

        await SaveKeysAsync();

        Assert.True(log.Has("answered with something other than a verdict. Status=502"));
        Assert.False(log.Has("could not be reached"));
    }
    // ReSharper restore AccessToDisposedClosure

    [Fact]
    public async Task A_pass_is_good_for_one_sending()
    {
        await SaveKeysAsync();
        long id = await OpenToAnyoneAsync();
        string pass = Cloudflare.GivePass();
        await SendCheckedAsync(id, pass);

        await TestWorkspace.AssertRefusedAsync(Refusal.RobotCheckNotPassed, () => SendCheckedAsync(id, pass));

        Assert.Single(await TaskIdsAsync());
    }

    [Fact]
    public async Task The_change_list_says_that_the_keys_changed_and_never_what_they_are()
    {
        await SaveKeysAsync();
        Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await SaveKeysAsync();
        Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await Keys().RemoveKeysAsync(Ct);
        await Keys().RemoveKeysAsync(Ct);

        Assert.Equal(
            [("Set", "None"), ("Set", "Replaced"), ("None", "Set")],
            (await Settings.GetChangesAsync(Ct)).Where(change => change.Setting == OrganisationSetting.TurnstileKeys).Select(change => (change.From.Single(), change.To.Single())));
    }

    [Fact]
    public async Task Without_keys_or_after_they_are_removed_nothing_is_asked_of_Cloudflare()
    {
        long id = await OpenToAnyoneAsync();
        Assert.Null((await Outside.GetPublicFormAsync(await Forms.KeyAsync(id), Ct)).TurnstileSiteKey);
        await SendAsync(id);
        Assert.Empty(Cloudflare.Asked);

        await SaveKeysAsync();
        await Keys().RemoveKeysAsync(Ct);
        int asked = Cloudflare.Asked.Count;
        await SendAsync(id);

        Assert.Equal(asked, Cloudflare.Asked.Count);
        Assert.Null((await Keys().GetSettingsAsync(Ct)).SiteKey);
    }

    [Fact]
    public async Task With_keys_a_sending_without_a_passed_check_is_refused_on_every_public_form_and_one_with_it_is_taken()
    {
        await SaveKeysAsync();
        foreach (long id in new[] { await OpenToAnyoneAsync(), await OpenToAnyoneAsync() })
        {
            Assert.Equal(FakeTurnstile.SITE_KEY, (await Outside.GetPublicFormAsync(await Forms.KeyAsync(id), Ct)).TurnstileSiteKey);
            foreach (string? wrong in new[] { null, " ", "made up", new string('a', 3000) })
                await TestWorkspace.AssertRefusedAsync(Refusal.RobotCheckNotPassed, () => SendCheckedAsync(id, wrong));

            await SendCheckedAsync(id);
        }

        Assert.Equal(2, (await TaskIdsAsync()).Count);
        Assert.Equal(0, await ToldAsync());
    }

    [Fact]
    public async Task Hasanas_own_checks_still_count_beside_a_passed_one()
    {
        await SaveKeysAsync();
        PublicFormSubmission filled = await FillAsync(await Forms.KeyAsync(await OpenToAnyoneAsync()));
        filled.RobotCheck = Cloudflare.GivePass();

        await TestWorkspace.AssertRefusedAsync(Refusal.SendingNotChecked, () => Outside.SendPublicFormAsync(filled, Ct));
        filled.HiddenAnswer = "typed";
        await TestWorkspace.AssertRefusedAsync(Refusal.SendingNotChecked, () => SendFilledAsync(filled));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task While_Cloudflare_cannot_be_reached_nobody_without_an_account_can_send_and_nobody_is_told(bool isSilent)
    {
        await SaveKeysAsync();
        long id = await OpenToAnyoneAsync();
        (Cloudflare.IsSilent, Cloudflare.IsDown) = (isSilent, !isSilent);

        await TestWorkspace.AssertRefusedAsync(Refusal.RobotCheckUnreachable, () => SendCheckedAsync(id));

        Assert.Empty(await TaskIdsAsync());
        Assert.Equal(0, await ToldAsync());
        Assert.Equal(TurnstileKeyState.Accepted, (await Keys().GetSettingsAsync(Ct)).State);
        (Cloudflare.IsSilent, Cloudflare.IsDown) = (false, false);
        await SendCheckedAsync(id);
    }

    [Fact]
    public async Task People_signed_in_are_not_asked_for_the_check()
    {
        await SaveKeysAsync();
        long id = await OpenToAnyoneAsync();
        int asked = Cloudflare.Asked.Count;
        Cloudflare.IsDown = true;

        await Forms.SendAsync((Cast.Omar, id, "A banner"));
        await Server.Api<IPublicFormService>(Cast.Omar.Browser).SendPublicFormAsync(await FillAsync(await Forms.KeyAsync(id)), Ct);

        Assert.Equal(2, (await TaskIdsAsync()).Count);
        Assert.Equal(asked, Cloudflare.Asked.Count);
    }

    [Fact]
    public async Task Workspace_admins_are_told_once_each_time_Cloudflare_comes_to_refuse_the_keys()
    {
        TestWorkspace.Member second = await Cast.Workspace.AddAdminAsync("Huda Salem");
        await SaveKeysAsync();
        long id = await OpenToAnyoneAsync();

        Cloudflare.ShouldRefuseKeys = true;
        await TestWorkspace.AssertRefusedAsync(Refusal.RobotCheckUnreachable, () => SendCheckedAsync(id));
        await TestWorkspace.AssertRefusedAsync(Refusal.RobotCheckUnreachable, () => SendCheckedAsync(id));

        Assert.Equal((1, 1, 0), (await ToldAsync(), await Cast.Workspace.ToldAsync(second, NoticeKind.TurnstileRefused), await Cast.Workspace.ToldAsync(Cast.Lina, NoticeKind.TurnstileRefused)));
        Assert.Equal(TurnstileKeyState.Refused, (await Keys().GetSettingsAsync(Ct)).State);

        Cloudflare.ShouldRefuseKeys = false;
        await SendCheckedAsync(id);
        Cloudflare.ShouldRefuseKeys = true;
        await TestWorkspace.AssertRefusedAsync(Refusal.RobotCheckUnreachable, () => SendCheckedAsync(id));
        Assert.Equal(2, await ToldAsync());
    }

    [Fact]
    public async Task Two_sendings_at_once_tell_of_the_same_refusal_once()
    {
        await SaveKeysAsync();
        long id = await OpenToAnyoneAsync();
        PublicFormSubmission[] both = [await CheckedAsync(id), await CheckedAsync(id)];
        TaskCompletionSource areBothAsked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int asked = 0;
        Cloudflare.ShouldRefuseKeys = true;
        Cloudflare.WhileAsked = async () =>
        {
            if (Interlocked.Increment(ref asked) == both.Length)
                areBothAsked.SetResult();

            await areBothAsked.Task;
        };

        Refusal?[] outcomes = await Task.WhenAll(both.Select(filled => TestWorkspace.OutcomeAsync(() => SendFilledAsync(filled))));

        Assert.Equal([Refusal.RobotCheckUnreachable, Refusal.RobotCheckUnreachable], outcomes);
        Assert.Equal(1, await ToldAsync());
    }

    [Fact]
    public async Task A_refusal_of_keys_replaced_meanwhile_says_nothing_of_the_new_ones()
    {
        await SaveKeysAsync();
        PublicFormSubmission filled = await CheckedAsync(await OpenToAnyoneAsync());
        Cloudflare.WhileAsked = async () =>
        {
            Cloudflare.WhileAsked = null;
            await SaveKeysAsync();
            Cloudflare.ShouldRefuseKeys = true;
        };

        await TestWorkspace.AssertRefusedAsync(Refusal.RobotCheckUnreachable, () => SendFilledAsync(filled));

        Assert.Equal(TurnstileKeyState.Accepted, (await Keys().GetSettingsAsync(Ct)).State);
        Assert.Equal(0, await ToldAsync());
    }

    [Fact]
    public async Task Cloudflare_is_told_the_secret_and_the_visitors_token_and_nothing_else()
    {
        await SaveKeysAsync();

        await SendCheckedAsync(await OpenToAnyoneAsync());

        Assert.Equal(["response", "secret"], Cloudflare.Asked[^1].Select(part => part.Key).Order());
    }

    private static TurnstileKeysForm KeysForm() => new() { SiteKey = $" {FakeTurnstile.SITE_KEY} ", Secret = $" {FakeTurnstile.SECRET} ", IsSiteKeyChecked = true };

    private ITurnstileService Keys(TestWorkspace.Member? member = null) => Server.Api<ITurnstileService>((member ?? Cast.Workspace.Admin).Browser);

    private Task<TurnstileSettings> SaveKeysAsync() => Keys().SaveKeysAsync(KeysForm(), Ct);

    /// <summary>How many times the first workspace admin was told that Cloudflare refuses the keys.</summary>
    private Task<int> ToldAsync() => Cast.Workspace.ToldAsync(Cast.Workspace.Admin, NoticeKind.TurnstileRefused);

    /// <summary>The Form filled in by Nada with what the check gave their browser.</summary>
    private Task<PublicFormSubmission> CheckedAsync(long formId) => CheckedAsync(formId, Cloudflare.GivePass());

    /// <summary>The Form filled in by Nada with <paramref name="token" /> as what the check gave their browser.</summary>
    private async Task<PublicFormSubmission> CheckedAsync(long formId, string? token)
    {
        PublicFormSubmission filled = await FillAsync(await Forms.KeyAsync(formId));
        filled.RobotCheck = token;
        return filled;
    }

    private async Task<PublicFormReceipt> SendCheckedAsync(long formId) => await SendFilledAsync(await CheckedAsync(formId));

    private async Task<PublicFormReceipt> SendCheckedAsync(long formId, string? token) => await SendFilledAsync(await CheckedAsync(formId, token));
}
