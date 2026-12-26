using System.Buffers.Binary;
using System.Net;
using System.Text;
using Hasana.Application.Branding;
using Hasana.Application.Email;
using Hasana.Application.Invites;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Setup;
using Hasana.Domain.Extensions;
using Hasana.Domain.Organisations;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

[Collection<OrganisationTests>]
public sealed class OrganisationBrandingTests(PostgresContainer postgres)
{
    private const string SVG = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><script>alert(1)</script></svg>""";

    /// <summary>A PNG signature and the header chunk of a picture one pixel square.</summary>
    private static readonly byte[] PNG = Png(1, 1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_visitor_who_is_not_signed_in_sees_the_name_logo_and_colours()
    {
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        IOrganisationBrandingService admin = await SetUpAsync(server);

        await admin.ChangeAsync(Form(form =>
        {
            form.Name = "  Al-Noor ";
            form.Colour = "#0B5CAD";
            form.DarkColour = "#8ab4f8";
            form.Logo = Logo(Encoding.UTF8.GetBytes(SVG));
        }), Ct);

        OrganisationBranding seen = await server.Api<IOrganisationBrandingService>().GetAsync(Ct);
        Assert.Equal(("Al-Noor", "#0b5cad", "#8ab4f8"), (seen.Name, seen.Colour, seen.DarkColour));
        Assert.NotNull(seen.LogoId);
        Assert.Null(seen.DarkLogoId);
        Assert.Equal(4, server.Files.Keys.Count);
    }

    [Fact]
    public async Task An_SVG_logo_is_served_so_that_it_can_run_nothing()
    {
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        IOrganisationBrandingService admin = await SetUpAsync(server);
        await admin.ChangeAsync(Form(form => form.Logo = Logo(Encoding.UTF8.GetBytes(SVG))), Ct);
        long id = (await admin.GetAsync(Ct)).LogoId!.Value;
        using HttpClient visitor = server.CreateClient();

        using HttpResponseMessage response = await visitor.GetAsync(BrandingRoutes.LogoPathOf(id), Ct);

        Assert.Equal("image/svg+xml", response.Content.Headers.ContentType?.MediaType);
        string policy = response.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("sandbox", policy);
        Assert.Contains("default-src 'none'", policy);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal(SVG, await response.Content.ReadAsStringAsync(Ct));
        using HttpResponseMessage icon = await visitor.GetAsync(BrandingRoutes.LogoPathOf(id, LogoImage.HomeIcon), Ct);
        Assert.Equal("image/png", icon.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task A_replaced_logo_is_kept_for_workspace_admins_alone()
    {
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        CookieContainer adminBrowser = new();
        await server.Api<ISetupService>(adminBrowser).SetUpAsync(SetupTests.Form(), Ct);
        IOrganisationBrandingService admin = server.Api<IOrganisationBrandingService>(adminBrowser);
        await admin.ChangeAsync(Form(form => form.Logo = Logo(PNG)), Ct);
        long old = (await admin.GetAsync(Ct)).LogoId!.Value;

        await admin.ChangeAsync(Form(form => form.ShouldRemoveLogo = true), Ct);

        Assert.Null((await admin.GetAsync(Ct)).LogoId);
        using HttpClient visitor = server.CreateClient();
        using HttpResponseMessage refused = await visitor.GetAsync(BrandingRoutes.LogoPathOf(old), Ct);
        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        using HttpClient signedIn = server.CreateDefaultClient(new CookieContainerHandler(adminBrowser));
        using HttpResponseMessage kept = await signedIn.GetAsync(BrandingRoutes.LogoPathOf(old), Ct);
        Assert.Equal(HttpStatusCode.OK, kept.StatusCode);
    }

    [Fact]
    public async Task Removing_the_logo_removes_the_dark_one_and_keeps_the_name()
    {
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        IOrganisationBrandingService admin = await SetUpAsync(server);
        await admin.ChangeAsync(Form(form =>
        {
            form.Logo = Logo(PNG);
            form.DarkLogo = new LogoUpload { Content = PNG };
        }), Ct);

        await admin.ChangeAsync(Form(form => form.ShouldRemoveLogo = true), Ct);

        OrganisationBranding branding = await admin.GetAsync(Ct);
        Assert.Equal(("Al-Noor Studio", null, null), (branding.Name, branding.LogoId, branding.DarkLogoId));
    }

    [Fact]
    public async Task Each_changed_part_is_listed_with_its_old_and_new_value()
    {
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        CookieContainer adminBrowser = new();
        await server.Api<ISetupService>(adminBrowser).SetUpAsync(SetupTests.Form(), Ct);
        IOrganisationBrandingService admin = server.Api<IOrganisationBrandingService>(adminBrowser);
        await admin.ChangeAsync(Form(form =>
        {
            form.Name = "Al-Noor";
            form.Colour = "#0b5cad";
            form.DarkColour = "#8ab4f8";
            form.Logo = Logo(PNG);
        }), Ct);

        await admin.ChangeAsync(Form(form =>
        {
            form.Name = "Al-Noor";
            form.Colour = "#0b5cad";
            form.DarkColour = "#8ab4f8";
        }), Ct);

        long logo = (await admin.GetAsync(Ct)).LogoId!.Value;
        IReadOnlyList<SettingChange> changes = await server.Api<IOrganisationSettingsService>(adminBrowser).GetChangesAsync(Ct);
        Assert.Equal(
            [
                (OrganisationSetting.DarkBrandColour, "", "#8ab4f8"),
                (OrganisationSetting.BrandColour, "", "#0b5cad"),
                (OrganisationSetting.Logo, "", logo.ToInvariantString()),
                (OrganisationSetting.OrganisationName, "Al-Noor Studio", "Al-Noor"),
            ],
            changes.Select(change => (change.Setting, string.Join(',', change.From), string.Join(',', change.To))));
    }

    [Theory]
    [InlineData("#ffd400", "#ffd400", Refusal.LowContrastBrandColour)]
    [InlineData("#0b5cad", "#0b5cad", Refusal.LowContrastDarkBrandColour)]
    [InlineData("#0b5cad", null, Refusal.IncompleteBrandColours)]
    [InlineData("blue", "#8ab4f8", Refusal.InvalidBrandColour)]
    public async Task A_colour_that_does_not_read_or_stands_alone_is_refused(string? colour, string? darkColour, Refusal expected)
    {
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        IOrganisationBrandingService admin = await SetUpAsync(server);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => admin.ChangeAsync(Form(form =>
        {
            form.Colour = colour;
            form.DarkColour = darkColour;
        }), Ct));

        Assert.Equal(expected, refusal.Reason);
        Assert.Null((await admin.GetAsync(Ct)).Colour);
    }

    [Theory]
    [InlineData("<html xmlns=\"http://www.w3.org/1999/xhtml\"></html>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\">")]
    [InlineData("GIF89a")]
    public async Task A_file_that_is_no_PNG_or_SVG_is_refused_and_not_kept(string content)
    {
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        IOrganisationBrandingService admin = await SetUpAsync(server);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(
            () => admin.ChangeAsync(Form(form => form.Logo = Logo(Encoding.UTF8.GetBytes(content))), Ct));

        Assert.Equal(Refusal.InvalidLogo, refusal.Reason);
        Assert.Empty(server.Files.Keys);
    }

    [Fact]
    public async Task A_logo_over_1_MB_and_a_dark_logo_without_a_logo_are_refused()
    {
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        IOrganisationBrandingService admin = await SetUpAsync(server);
        byte[] large = [.. PNG, .. new byte[LogoUpload.SIZE_LIMIT]];

        RefusedException tooLarge = await Assert.ThrowsAsync<RefusedException>(() => admin.ChangeAsync(Form(form => form.Logo = Logo(large)), Ct));
        RefusedException alone = await Assert.ThrowsAsync<RefusedException>(
            () => admin.ChangeAsync(Form(form => form.DarkLogo = new LogoUpload { Content = PNG }), Ct));

        Assert.Equal(Refusal.LogoTooLarge, tooLarge.Reason);
        Assert.Equal(Refusal.DarkLogoWithoutLogo, alone.Reason);
    }

    [Fact]
    public async Task Removing_the_logo_while_another_adds_a_dark_one_never_leaves_a_dark_logo_alone()
    {
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        IOrganisationBrandingService admin = await SetUpAsync(server);
        for (int attempt = 0; attempt < 5; attempt++)
        {
            await admin.ChangeAsync(Form(form => form.Logo = Logo(PNG)), Ct);

            Task remove = admin.ChangeAsync(Form(form => form.ShouldRemoveLogo = true), Ct);
            Task add = admin.ChangeAsync(Form(form => form.DarkLogo = new LogoUpload { Content = PNG }), Ct);
            await Task.WhenAll(remove, add).ContinueWith(_ => { }, Ct, TaskContinuationOptions.None, TaskScheduler.Default);

            OrganisationBranding branding = await admin.GetAsync(Ct);
            Assert.False(branding is { LogoId: null, DarkLogoId: not null });
        }
    }

    [Fact]
    public async Task A_visitor_cannot_change_the_branding()
    {
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        await SetUpAsync(server);

        await Assert.ThrowsAnyAsync<Exception>(() => server.Api<IOrganisationBrandingService>().ChangeAsync(Form(), Ct));
    }

    [Fact]
    public async Task The_page_arrives_with_the_brand_colours_and_icons_and_without_a_logo_keeps_Hasanas()
    {
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        IOrganisationBrandingService admin = await SetUpAsync(server);
        using HttpClient visitor = server.CreateClient();
        string plain = await visitor.GetStringAsync("/sign-in", Ct);

        await admin.ChangeAsync(Form(form =>
        {
            form.Colour = "#0b5cad";
            form.DarkColour = "#8ab4f8";
            form.Logo = Logo(PNG);
        }), Ct);
        long id = (await admin.GetAsync(Ct)).LogoId!.Value;

        Assert.Contains("<style id=\"brand-style\"></style>", plain);
        Assert.Contains("href=\"icon-192.png\"", plain);
        foreach (string address in new[] { "/", "/sign-in", "/index.html" })
        {
            string page = await visitor.GetStringAsync(address, Ct);
            Assert.Contains("--color-primary:#0b5cad", page);
            Assert.Contains("--color-primary:#8ab4f8", page);
            Assert.Contains(BrandingRoutes.LogoPathOf(id, LogoImage.Favicon), page);
            Assert.Contains(BrandingRoutes.LogoPathOf(id, LogoImage.HomeIcon), page);
        }
    }

    [Fact]
    public async Task An_invite_email_carries_the_logo_the_button_colour_and_the_organisation_as_sender()
    {
        Outbox outbox = new();
        await using IsolatedDatabase database = await postgres.TakeIsolatedDatabaseAsync();
        await using HasanaServer server = new(database.ConnectionString, HasanaServer.Email(outbox));
        CookieContainer browser = new();
        await server.Api<ISetupService>(browser).SetUpAsync(SetupTests.Form(), Ct);
        await server.Api<IOrganisationBrandingService>(browser).ChangeAsync(Form(form =>
        {
            form.Colour = "#0b5cad";
            form.DarkColour = "#8ab4f8";
            form.Logo = Logo(PNG);
        }), Ct);

        SentInvite sent = await server.Api<IInviteService>(browser).InviteAsync(new InviteForm { Name = "Omar Haddad", Email = "omar@alnoor.example" }, Ct);

        EmailMessage message = Assert.Single(outbox.Sent);
        Assert.Equal("\u2068Al-Noor Studio\u2069 على Hasana", message.SenderName);
        Assert.Contains($"href=\"{Outbox.PUBLIC_URL}{InviteLink.PathOf(sent.Token)}\"", message.Html);
        Assert.Contains("dir=\"rtl\"", message.Html);
        Assert.Contains("background:#0b5cad;color:#ffffff", message.Html);
        Assert.Contains($"cid:{EmailMessage.LOGO_CONTENT_ID}", message.Html);
        Assert.Equal(PNG, message.Logo);
        Assert.Contains(sent.Token, message.Body);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(100_000, 1)]
    public async Task A_PNG_with_no_sane_size_or_a_cut_header_is_refused(int width, int height)
    {
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        IOrganisationBrandingService admin = await SetUpAsync(server);

        foreach (byte[] broken in new[] { Png(width, height), PNG[..24] })
        {
            RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => admin.ChangeAsync(Form(form => form.Logo = Logo(broken)), Ct));
            Assert.Equal(Refusal.InvalidLogo, refusal.Reason);
        }
    }

    [Fact]
    public async Task An_SVG_with_its_own_entities_as_Illustrator_writes_it_is_accepted()
    {
        const string illustrator = """
                                   <?xml version="1.0" encoding="utf-8"?>
                                   <!DOCTYPE svg PUBLIC "-//W3C//DTD SVG 1.1//EN" "http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd" [
                                       <!ENTITY ns_svg "http://www.w3.org/2000/svg">
                                       <!ENTITY ns_xlink "http://www.w3.org/1999/xlink">
                                   ]>
                                   <svg version="1.1" xmlns="&ns_svg;" xmlns:xlink="&ns_xlink;" viewBox="0 0 10 10"><rect width="10" height="10"/></svg>
                                   """;
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        IOrganisationBrandingService admin = await SetUpAsync(server);

        await admin.ChangeAsync(Form(form => form.Logo = Logo(Encoding.UTF8.GetBytes(illustrator))), Ct);

        Assert.NotNull((await admin.GetAsync(Ct)).LogoId);
    }

    [Theory]
    [InlineData("""<!ENTITY a "aaaaaaaaaa"><!ENTITY b "&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;"><!ENTITY c "&b;&b;&b;&b;&b;&b;&b;&b;&b;&b;"><!ENTITY d "&c;&c;&c;&c;&c;&c;&c;&c;&c;&c;"><!ENTITY e "&d;&d;&d;&d;&d;&d;&d;&d;&d;&d;"><!ENTITY f "&e;&e;&e;&e;&e;&e;&e;&e;&e;&e;"><!ENTITY x "&f;&f;&f;&f;&f;&f;&f;&f;&f;&f;">""")]
    public async Task An_SVG_that_expands_without_bound_is_refused(string entities)
    {
        string svg = $"""<!DOCTYPE svg [{entities}]><svg xmlns="http://www.w3.org/2000/svg"><text>&x;</text></svg>""";
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        IOrganisationBrandingService admin = await SetUpAsync(server);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => admin.ChangeAsync(Form(form => form.Logo = Logo(Encoding.UTF8.GetBytes(svg))), Ct));

        Assert.Equal(Refusal.InvalidLogo, refusal.Reason);
    }

    [Fact]
    public async Task An_SVG_never_reads_what_its_entities_point_at()
    {
        const string svg = """<!DOCTYPE svg [<!ENTITY x SYSTEM "file:///no/such/file">]><svg xmlns="http://www.w3.org/2000/svg"><text>&x;</text></svg>""";
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        IOrganisationBrandingService admin = await SetUpAsync(server);

        await admin.ChangeAsync(Form(form => form.Logo = Logo(Encoding.UTF8.GetBytes(svg))), Ct);

        Assert.NotNull((await admin.GetAsync(Ct)).LogoId);
    }

    [Theory]
    [InlineData("Al-Noor\r\nStudio")]
    [InlineData("Al-Noor\tStudio")]
    public async Task A_name_with_a_control_character_is_refused_here_and_at_setup(string name)
    {
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        SetupForm setup = SetupTests.Form();
        setup.OrganisationName = name;
        RefusedException atSetup = await Assert.ThrowsAsync<RefusedException>(() => server.Api<ISetupService>().SetUpAsync(setup, Ct));
        IOrganisationBrandingService admin = await SetUpAsync(server);

        RefusedException here = await Assert.ThrowsAsync<RefusedException>(() => admin.ChangeAsync(Form(form => form.Name = name), Ct));

        Assert.Equal((Refusal.MissingOrganisationName, Refusal.MissingOrganisationName), (atSetup.Reason, here.Reason));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Invites_and_password_resets_go_without_the_logo_when_storage_fails_or_never_answers(bool isSilent)
    {
        Outbox outbox = new();
        await using IsolatedDatabase database = await postgres.TakeIsolatedDatabaseAsync();
        await using HasanaServer server = new(database.ConnectionString, HasanaServer.Email(outbox));
        CookieContainer browser = new();
        SetupForm setup = SetupTests.Form();
        await server.Api<ISetupService>(browser).SetUpAsync(setup, Ct);
        await server.Api<IOrganisationBrandingService>(browser).ChangeAsync(Form(form => form.Logo = Logo(PNG)), Ct);
        server.Files.IsSilent = isSilent;
        server.Files.IsFailing = !isSilent;

        SentInvite sent = await server.Api<IInviteService>(browser).InviteAsync(new InviteForm { Name = "Omar Haddad", Email = "omar@alnoor.example" }, Ct);
        await server.Api<IPasswordResetService>().RequestAsync(new PasswordResetRequest { Email = setup.AdminEmail }, Ct);

        Assert.True(sent.IsEmailed);
        Assert.Equal(2, outbox.Sent.Count);
        Assert.All(outbox.Sent, email => Assert.Null(email.Logo));
        Assert.All(outbox.Sent, email => Assert.Contains("Al-Noor Studio", email.Html));
        Assert.Contains("Al-Noor Studio", outbox.Sent[1].Body);
    }

    [Fact]
    public async Task An_invite_on_an_install_without_email_never_asks_storage_for_the_logo()
    {
        await using HasanaSession server = await HasanaServer.StartAsync(postgres);
        CookieContainer browser = new();
        await server.Api<ISetupService>(browser).SetUpAsync(SetupTests.Form(), Ct);
        await server.Api<IOrganisationBrandingService>(browser).ChangeAsync(Form(form => form.Logo = Logo(PNG)), Ct);
        int opens = server.Files.Opens;

        SentInvite sent = await server.Api<IInviteService>(browser).InviteAsync(new InviteForm { Name = "Omar Haddad", Email = "omar@alnoor.example" }, Ct);

        Assert.False(sent.IsEmailed);
        Assert.Equal(opens, server.Files.Opens);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/sign-in")]
    [InlineData("/index.html")]
    public async Task The_page_loads_with_Hasanas_own_look_while_the_database_is_down(string address)
    {
        await using HasanaServer server = new("Host=127.0.0.1;Port=1;Database=hasana;Username=hasana;Password=hasana", HasanaServer.WebOnly);
        using HttpClient visitor = server.CreateClient();

        using HttpResponseMessage response = await visitor.GetAsync(address, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("<style id=\"brand-style\"></style>", await response.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>
    ///     The read is over before the page is served: a query still running when its request ends puts its connection back in
    ///     the pool mid-read, and the next user of it waits for ever.
    /// </summary>
    [Fact]
    public async Task The_page_loads_with_Hasanas_own_look_when_the_database_never_answers()
    {
        LingeringQueryStop queries = new();
        await using IsolatedDatabase database = await postgres.TakeIsolatedDatabaseAsync();
        await using HasanaServer server = new(database.ConnectionString, builder =>
        {
            HasanaServer.WebOnly(builder);
            builder.ConfigureTestServices(services => services.ConfigureDbContext<HasanaDbContext>(options => options.AddInterceptors(queries)));
        });
        await server.Api<ISetupService>(new CookieContainer()).SetUpAsync(SetupTests.Form(), Ct);
        await using NpgsqlConnection holder = new(database.ConnectionString);
        await holder.OpenAsync(Ct);
        await using NpgsqlTransaction transaction = await holder.BeginTransactionAsync(Ct);
        await using NpgsqlCommand hold = new("LOCK TABLE organisations IN ACCESS EXCLUSIVE MODE", holder, transaction);
        await hold.ExecuteNonQueryAsync(Ct);
        using HttpClient visitor = server.CreateClient();

        using HttpResponseMessage response = await visitor.GetAsync("/sign-in", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("<style id=\"brand-style\"></style>", await response.Content.ReadAsStringAsync(Ct));
        Assert.True(queries.HasStopped);
    }

    private static byte[] Png(int width, int height)
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, .. "IHDR"u8, .. new byte[17]];
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20), height);
        return png;
    }

    private static async Task<IOrganisationBrandingService> SetUpAsync(HasanaSession server)
    {
        CookieContainer browser = new();
        await server.Api<ISetupService>(browser).SetUpAsync(SetupTests.Form(), Ct);
        return server.Api<IOrganisationBrandingService>(browser);
    }

    private static BrandingForm Form(Action<BrandingForm>? change = null)
    {
        BrandingForm form = new() { Name = "Al-Noor Studio" };
        change?.Invoke(form);
        return form;
    }

    private static LogoUpload Logo(byte[] content) => new() { Content = content, EmailPng = PNG, Favicon = PNG, HomeIcon = PNG };
}
