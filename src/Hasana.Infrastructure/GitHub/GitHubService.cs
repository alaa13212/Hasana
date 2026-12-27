using System.Security.Cryptography;
using System.Text.Json;
using Hasana.Application.Agents;
using Hasana.Application.GitHub;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.GitHub;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.GitHub;

internal sealed class GitHubService(HasanaDbContext db, IGitHubClient client, IOrganisationSecrets secrets, ICurrentPerson currentPerson, IHasanaAddress address, IPersonalStates states) : IGitHubService
{
    private const int NAME_SUFFIX_BYTES = 3;

    /// <summary>The advisory lock that keeps the organisation to one connection.</summary>
    private const long CONNECTION_LOCK_KEY = 0x48_41_53_41_4E_47;

    private static readonly StatePurpose APP_CREATION = new("Hasana GitHub App manifest", TimeSpan.FromHours(1), Refusal.GitHubKeysRefused);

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
        return await ConnectAsync(server, async () =>
        {
            string slug = await client.ReadSlugAsync(new GitHubCredentials(server, appId, form.PrivateKey), cancellationToken);
            return new GitHubAppKeys(appId, slug, form.PrivateKey, form.WebhookSecret.Trim());
        }, cancellationToken);
    }

    public async Task<GitHubManifest> StartManifestAsync(GitHubManifestForm form, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        string server = ServerOf(form.ServerAddress);
        string organisation = form.Organisation.Trim();
        string owner = organisation.Length == 0 ? string.Empty : $"/organizations/{Uri.EscapeDataString(organisation)}";
        string state = states.Seal(APP_CREATION, server);
        string manifest = JsonSerializer.Serialize(new
        {
            Name = $"Hasana {Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(NAME_SUFFIX_BYTES))}",
            Url = address.Root,
            HookAttributes = new { Url = address.Root + GitHubRoutes.WEBHOOKS, Active = true },
            RedirectUrl = address.Root + GitHubRoutes.SETTINGS_PAGE,
            Public = false,
            DefaultPermissions = new { PullRequests = "read", Metadata = "read" },
            DefaultEvents = GitHubWebhooks.TRACKED_EVENTS,
        }, MANIFEST_OPTIONS);
        return new GitHubManifest($"{server}{owner}/settings/apps/new?state={Uri.EscapeDataString(state)}", manifest);
    }

    public async Task<GitHubSettings> CompleteManifestAsync(GitHubManifestAnswer answer, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        string server = states.Open(APP_CREATION, answer.State);
        return await ConnectAsync(server, () => client.ConvertManifestAsync(server, answer.Code, cancellationToken), cancellationToken);
    }

    public async Task<GitHubSettings> SwitchBotReviewsAsync(BotReviewsSwitch change, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        GitHubConnection? connection = null;
        await ChangeHoldingGitHubConnectionAsync(async () =>
        {
            connection = await db.GitHubConnections.SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.GitHubNotConnected);
            connection.ShouldCountBotReviews = change.IsOn;
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
        return SettingsOf(connection);
    }

    public async Task<GitHubSettings> DisconnectAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await ChangeHoldingGitHubConnectionAsync(async () =>
        {
            await db.GitHubConnections.ExecuteDeleteAsync(cancellationToken);
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
        return SettingsOf(null);
    }

    /// <summary>
    ///     Connects the app on <paramref name="server" /> whose keys <paramref name="readKeys" /> asks GitHub for; refuses when GitHub does, and with
    ///     <see cref="Refusal.GitHubConnectionChanged" /> when the connection changed while GitHub was asked.
    /// </summary>
    private async Task<GitHubSettings> ConnectAsync(string server, Func<Task<GitHubAppKeys>> readKeys, CancellationToken cancellationToken)
    {
        string? replacedKey = await db.GitHubConnections.Select(held => held.PrivateKey).SingleOrDefaultAsync(cancellationToken);
        GitHubAppKeys keys;
        try
        {
            keys = await readKeys();
        }
        catch (GitHubException exception)
        {
            throw new RefusedException(exception.Reason);
        }

        GitHubConnection? connection = null;
        await ChangeHoldingGitHubConnectionAsync(async () =>
        {
            connection = await db.GitHubConnections.SingleOrDefaultAsync(cancellationToken);
            if (connection?.PrivateKey != replacedKey)
                throw new RefusedException(Refusal.GitHubConnectionChanged);

            connection ??= db.GitHubConnections.Add(new GitHubConnection()).Entity;
            connection.ServerAddress = server;
            connection.AppId = keys.AppId;
            connection.Slug = keys.Slug;
            connection.PrivateKey = secrets.Encrypt(keys.PrivateKey, SecretPlace.GITHUB_PRIVATE_KEY);
            connection.WebhookSecret = secrets.Encrypt(keys.WebhookSecret, SecretPlace.GITHUB_WEBHOOK_SECRET);
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
        return SettingsOf(connection);
    }

    /// <summary>Runs <paramref name="change" /> while nothing else changes the GitHub connection.</summary>
    private Task ChangeHoldingGitHubConnectionAsync(Func<Task> change) => db.ChangeHoldingAsync($"SELECT pg_advisory_xact_lock({CONNECTION_LOCK_KEY})", change);

    private GitHubSettings SettingsOf(GitHubConnection? connection) => new(
        connection is null ? null : ConnectedGitHubApp.From(connection),
        address.Root + GitHubRoutes.WEBHOOKS);

    private static string ServerOf(string typed)
    {
        string server = typed.Trim().TrimEnd('/');
        return server.Length == 0 ? GitHubConnection.PUBLIC_SERVER : server;
    }
}
