using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Hasana.Application.Agents;
using Hasana.Application.GitHub;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.GitHub;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Secrets;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.GitHub;

internal sealed class GitHubService(HasanaDbContext db, IGitHubClient client, IOrganisationSecrets secrets, ICurrentPerson currentPerson, ICurrentSession session, IHasanaAddress address, IDataProtectionProvider protection, TimeProvider clock) : IGitHubService
{
    private const string STATE_PURPOSE = "Hasana GitHub App manifest";
    private const int NAME_SUFFIX_BYTES = 3;

    /// <summary>The advisory lock that keeps the organisation to one connection.</summary>
    private const long CONNECTION_LOCK_KEY = 0x48_41_53_41_4E_47;

    /// <summary>How long an admin has to create the app on GitHub.</summary>
    private static readonly TimeSpan STATE_LIFETIME = TimeSpan.FromHours(1);

    private static readonly JsonSerializerOptions MANIFEST_OPTIONS = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public async Task<GitHubSettings> GetSettingsAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        return SettingsOf(await db.GitHubConnections.SingleOrDefaultAsync(cancellationToken));
    }

    public async Task<GitHubSettings> SaveKeysAsync(GitHubKeysForm form, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        string server = ServerOf(form.ServerAddress);
        long appId = form.AppId!.Value;
        try
        {
            string slug = await client.ReadSlugAsync(new GitHubCredentials(server, appId, form.PrivateKey), cancellationToken);
            return await ConnectAsync(server, new GitHubAppKeys(appId, slug, form.PrivateKey, form.WebhookSecret.Trim()), cancellationToken);
        }
        catch (GitHubException exception)
        {
            throw new RefusedException(exception.Reason);
        }
    }

    public async Task<GitHubManifest> StartManifestAsync(GitHubManifestForm form, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        string server = ServerOf(form.ServerAddress);
        string organisation = form.Organisation.Trim();
        string owner = organisation.Length == 0 ? string.Empty : $"/organizations/{Uri.EscapeDataString(organisation)}";
        string expiry = (clock.GetUtcNow() + STATE_LIFETIME).ToString("O", CultureInfo.InvariantCulture);
        string state = Protector().Protect(string.Join('\n', session.RequirePersonId().ToString(CultureInfo.InvariantCulture), expiry, server));
        string manifest = JsonSerializer.Serialize(new
        {
            Name = $"Hasana {Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(NAME_SUFFIX_BYTES))}",
            Url = address.Root,
            HookAttributes = new { Url = address.Root + GitHubRoutes.WEBHOOKS, Active = true },
            RedirectUrl = address.Root + GitHubRoutes.SETTINGS_PAGE,
            Public = false,
            DefaultPermissions = new { PullRequests = "read", Metadata = "read" },
            DefaultEvents = new[] { "pull_request", "pull_request_review" },
        }, MANIFEST_OPTIONS);
        return new GitHubManifest($"{server}{owner}/settings/apps/new?state={Uri.EscapeDataString(state)}", manifest);
    }

    public async Task<GitHubSettings> CompleteManifestAsync(GitHubManifestAnswer answer, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        string server = ServerIn(answer.State);
        try
        {
            return await ConnectAsync(server, await client.ConvertManifestAsync(server, answer.Code, cancellationToken), cancellationToken);
        }
        catch (GitHubException exception)
        {
            throw new RefusedException(exception.Reason);
        }
    }

    public async Task<GitHubSettings> SwitchBotReviewsAsync(BotReviewsSwitch change, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        GitHubConnection connection = await db.GitHubConnections.SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.GitHubNotConnected);
        connection.ShouldCountBotReviews = change.IsOn;
        await db.SaveChangesAsync(cancellationToken);
        return SettingsOf(connection);
    }

    public async Task<GitHubSettings> DisconnectAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.GitHubConnections.ExecuteDeleteAsync(cancellationToken);
        return SettingsOf(null);
    }

    private async Task<GitHubSettings> ConnectAsync(string server, GitHubAppKeys keys, CancellationToken cancellationToken)
    {
        GitHubConnection? connection = null;
        await db.ChangeHoldingAsync($"SELECT pg_advisory_xact_lock({CONNECTION_LOCK_KEY})", async () =>
        {
            connection = await db.GitHubConnections.SingleOrDefaultAsync(cancellationToken) ?? db.GitHubConnections.Add(new GitHubConnection()).Entity;
            connection.ServerAddress = server;
            connection.AppId = keys.AppId;
            connection.Slug = keys.Slug;
            connection.PrivateKey = secrets.Encrypt(keys.PrivateKey);
            connection.WebhookSecret = secrets.Encrypt(keys.WebhookSecret);
            await db.SaveChangesAsync(cancellationToken);
        });
        return SettingsOf(connection);
    }

    /// <summary>The server the admin asking started creating an app on, refused unless the state is theirs and not expired.</summary>
    private string ServerIn(string state)
    {
        string[] parts;
        try
        {
            parts = Protector().Unprotect(state).Split('\n');
        }
        catch (CryptographicException)
        {
            throw new RefusedException(Refusal.GitHubKeysRefused);
        }

        bool isTheirs = parts is [var person, var expiry, _]
                        && long.Parse(person, CultureInfo.InvariantCulture) == session.RequirePersonId()
                        && DateTimeOffset.Parse(expiry, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) > clock.GetUtcNow();
        return isTheirs ? parts[2] : throw new RefusedException(Refusal.GitHubKeysRefused);
    }

    private IDataProtector Protector() => protection.CreateProtector(STATE_PURPOSE);

    private GitHubSettings SettingsOf(GitHubConnection? connection) => new(
        connection is null ? null : new ConnectedGitHubApp(connection.ServerAddress, connection.AppId, connection.Slug, connection.InstallAddress, connection.ShouldCountBotReviews),
        address.Root + GitHubRoutes.WEBHOOKS);

    private static string ServerOf(string typed)
    {
        string server = typed.Trim().TrimEnd('/');
        return server.Length == 0 ? GitHubConnection.PUBLIC_SERVER : server;
    }
}
