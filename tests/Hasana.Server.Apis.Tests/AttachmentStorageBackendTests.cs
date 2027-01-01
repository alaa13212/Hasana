using System.Globalization;
using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Organisations;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>An install whose configuration puts attached files in object storage, over HTTP.</summary>
[Collection(typeof(ObjectStorageCollection))]
public sealed class AttachmentStorageBackendTests(PostgresContainer postgres, ObjectStorageContainers containers) : IAsyncLifetime
{
    private const string UNREACHABLE = "http://127.0.0.1:1";

    /// <summary>How long a link that is about to end still works.</summary>
    private static readonly TimeSpan LEFT = TimeSpan.FromSeconds(4);

    private static readonly HttpClient BROWSER = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await containers.Ready;

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_download_checks_the_right_to_read_then_redirects_to_a_signed_link(bool isS3)
    {
        await using Install install = await Install.StartAsync(postgres, isS3 ? containers.S3 : containers.AzureBlob);
        long attachment = await install.UploadAsync("hero.png", [7, 8, 9]);

        using HttpResponseMessage answer = await install.DownloadAsync(attachment, install.Owner);

        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        Assert.True(answer.Headers.CacheControl!.NoStore);
        using HttpResponseMessage file = await BROWSER.GetAsync(answer.Headers.Location, Ct);
        Assert.Equal([7, 8, 9], await file.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal(("image/png", "inline"), (file.Content.Headers.ContentType!.MediaType, file.Content.Headers.ContentDisposition!.DispositionType));

        using HttpResponseMessage stranger = await install.DownloadAsync(attachment, install.Outsider);
        Assert.Equal((HttpStatusCode.NotFound, null), (stranger.StatusCode, stranger.Headers.Location));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_SVG_is_never_shown_by_a_signed_link_which_carries_no_sandbox(bool isS3)
    {
        await using Install install = await Install.StartAsync(postgres, isS3 ? containers.S3 : containers.AzureBlob);
        long attachment = await install.UploadAsync("drawing.svg", [7, 8, 9]);

        using HttpResponseMessage shown = await install.DownloadAsync(attachment, install.Owner);
        using HttpResponseMessage saved = await install.SaveAsync(attachment);

        Assert.Equal((HttpStatusCode.OK, "image/svg+xml"), (shown.StatusCode, shown.Content.Headers.ContentType!.MediaType));
        Assert.EndsWith("; sandbox", Assert.Single(shown.Headers.GetValues("Content-Security-Policy")));
        Assert.Equal([7, 8, 9], await shown.Content.ReadAsByteArrayAsync(Ct));
        using HttpResponseMessage file = await BROWSER.GetAsync(saved.Headers.Location, Ct);
        Assert.Equal("attachment", file.Content.Headers.ContentDisposition!.DispositionType);

        using HttpResponseMessage stranger = await install.DownloadAsync(attachment, install.Outsider);
        Assert.Equal(HttpStatusCode.NotFound, stranger.StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_link_an_agent_gets_is_the_signed_one_which_saves_any_file_and_ends_after_60_minutes(bool isS3)
    {
        await using Install install = await Install.StartAsync(postgres, isS3 ? containers.S3 : containers.AzureBlob);
        long attachment = await install.UploadAsync("drawing.svg", [7, 8, 9]);

        AttachmentLink link = await install.LinkAsync(attachment);

        using HttpResponseMessage file = await BROWSER.GetAsync(link.Url, Ct);
        Assert.Equal([7, 8, 9], await file.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal("attachment", file.Content.Headers.ContentDisposition!.DispositionType);

        install.TurnBack(TimeSpan.FromMinutes(60) - LEFT);
        AttachmentLink ending = await install.LinkAsync(attachment);
        await Task.Delay(LEFT + TimeSpan.FromSeconds(1), TimeProvider.System, Ct);
        using HttpResponseMessage late = await BROWSER.GetAsync(ending.Url, Ct);
        Assert.False(late.IsSuccessStatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_file_that_is_not_in_the_storage_is_not_found(bool isS3)
    {
        await using Install install = await Install.StartAsync(postgres, isS3 ? containers.S3 : containers.AzureBlob);
        long attachment = await install.UploadAsync("hero.png", [1]);
        await install.ForgetFileAsync(attachment);

        using HttpResponseMessage answer = await install.DownloadAsync(attachment, install.Owner);

        Assert.Equal((HttpStatusCode.NotFound, null), (answer.StatusCode, answer.Headers.Location));
    }

    [Fact]
    public async Task Storage_that_cannot_be_reached_does_not_stop_the_start_and_is_logged()
    {
        Dictionary<string, string?> settings = new(containers.S3) { [S3StorageSettings.SERVICE_URL_KEY] = UNREACHABLE };
        await using Install install = await Install.StartAsync(postgres, settings);

        await install.Log.WaitForAsync("Attachment storage cannot be used", Ct);
        await Assert.ThrowsAnyAsync<Exception>(() => install.UploadAsync("hero.png", [1]));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public async Task An_upload_over_the_limit_is_refused_as_too_large_when_the_storage_fails_to_clean_up(int ceiling)
    {
        Dictionary<string, string?> settings = new(containers.S3) { [UploadCeiling.KEY] = ceiling.ToString(CultureInfo.InvariantCulture) };
        CleanupRefusingClient client = new(settings);
        await using Install install = await Install.StartAsync(postgres, new Setup(settings, services =>
        {
            S3StorageSettings bucket = S3StorageSettings.Read(ObjectStorageContainers.Configuration(settings));
            services.AddSingleton(bucket with { Client = client });
        }));

        await TestWorkspace.AssertRefusedAsync(Refusal.AttachmentTooLarge, () => install.UploadUnmeasuredAsync("take.mov", new byte[ceiling * 1024 * 1024 + 1]));
        Assert.True(client.DidRefuseAbort);
    }

    [Theory]
    [InlineData("Hasana__Storage", "Hasana:Storage=ftp")]
    [InlineData("Hasana__Storage", "Hasana:Storage=1")]
    [InlineData("Hasana__AzureBlob__AccountUrl", "Hasana:Storage=azureblob;Hasana:AzureBlob:Container=files;Hasana:AzureBlob:AccountUrl=http://account.example")]
    [InlineData("Hasana__S3__Bucket", "Hasana:Storage=s3")]
    [InlineData("Hasana__S3__Region", "Hasana:Storage=s3;Hasana:S3:Bucket=files")]
    [InlineData("Hasana__S3__SecretKey", "Hasana:Storage=s3;Hasana:S3:Bucket=files;Hasana:S3:Region=eu-west-1;Hasana:S3:AccessKey=key")]
    [InlineData("Hasana__S3__ServiceUrl", "Hasana:Storage=s3;Hasana:S3:Bucket=files;Hasana:S3:ServiceUrl=minio:9000")]
    [InlineData("Hasana__AzureBlob__Container", "Hasana:Storage=azureblob")]
    [InlineData("Hasana__AzureBlob__ConnectionString", "Hasana:Storage=azureblob;Hasana:AzureBlob:Container=files")]
    [InlineData("Hasana__AzureBlob__ConnectionString", "Hasana:Storage=azureblob;Hasana:AzureBlob:Container=files;Hasana:AzureBlob:ConnectionString=nonsense")]
    public async Task Wrong_configuration_stops_the_start_and_names_the_setting(string named, string settings)
    {
        await using HasanaServer server = new(postgres.SharedDatabase, builder =>
        {
            HasanaServer.WebOnly(builder);
            foreach (string[] setting in settings.Split(';').Select(pair => pair.Split('=', 2)))
                builder.UseSetting(setting[0], setting[1]);
        });

        InvalidOperationException stopped = Assert.Throws<InvalidOperationException>(() => server.CreateClient());

        Assert.Contains(named, stopped.Message, StringComparison.Ordinal);
    }

    /// <summary>An S3 client that may neither abort a multipart upload nor delete an object.</summary>
    private sealed class CleanupRefusingClient(IReadOnlyDictionary<string, string?> settings) : AmazonS3Client(
        settings[S3StorageSettings.ACCESS_KEY_KEY],
        settings[S3StorageSettings.SECRET_KEY_KEY],
        new AmazonS3Config { ServiceURL = settings[S3StorageSettings.SERVICE_URL_KEY], ForcePathStyle = true, AuthenticationRegion = REGION })
    {
        private const string REGION = "us-east-1";

        public bool DidRefuseAbort { get; private set; }

        public override Task<AbortMultipartUploadResponse> AbortMultipartUploadAsync(AbortMultipartUploadRequest request, CancellationToken cancellationToken = default)
        {
            DidRefuseAbort = true;
            throw new AmazonS3Exception("Access denied.");
        }

        public override Task<DeleteObjectResponse> DeleteObjectAsync(string bucketName, string key, CancellationToken cancellationToken = default) =>
            throw new AmazonS3Exception("Access denied.");
    }

    /// <summary>A set-up server that keeps its files where its configuration says, with one task in a private project.</summary>
    private sealed class Install : IAsyncDisposable
    {
        private TestWorkspace _workspace = null!;
        private long _task;

        public ServerLog Log { get; } = new(LogLevel.Error);

        public TestWorkspace.Member Owner { get; private set; } = null!;

        public TestWorkspace.Member Outsider { get; private set; } = null!;

        public static Task<Install> StartAsync(PostgresContainer postgres, IReadOnlyDictionary<string, string?> settings) => StartAsync(postgres, new Setup(settings, _ => { }));

        public static async Task<Install> StartAsync(PostgresContainer postgres, Setup setup)
        {
            Install install = new();
            install._workspace = await TestWorkspace.StartAloneAsync(postgres, builder =>
            {
                HasanaServer.WebOnly(builder);
                foreach ((string key, string? value) in setup.Settings)
                    builder.UseSetting(key, value);

                builder.ConfigureLogging(logging => logging.AddProvider(install.Log));
                builder.ConfigureTestServices(services => services.Remove(services.Single(service => service.ImplementationInstance is WorldFiles)));
                builder.ConfigureTestServices(setup.Replace);
            });
            install._workspace.Server.Clock.SetUtcNow(TimeProvider.System.GetUtcNow());
            install.Outsider = await install._workspace.AddPersonAsync("Omar Said");
            long team = await install._workspace.CreateTeamAsync("Art");
            install.Owner = await install._workspace.AddPersonToAsync("Mona Al-Saud", (team, TeamRole.Lead));
            long project = await install.Owner.CreateProjectAsync("Film", (team, ItemVisibility.Private));
            install._task = await install.Owner.QuickAddAsync(project, "Poster");
            return install;
        }

        public Task<long> UploadAsync(string name, byte[] content) =>
            new AttachmentCalls(_workspace, Owner).UploadAsync(new AttachmentPlace { TaskId = _task }, (name, new ByteArrayContent(content)));

        /// <summary>Uploads without saying the length beforehand.</summary>
        public Task<long> UploadUnmeasuredAsync(string name, byte[] content) =>
            new AttachmentCalls(_workspace, Owner).UploadAsync(new AttachmentPlace { TaskId = _task }, (name, new StreamContent(new UnmeasuredStream(content))));

        public Task<HttpResponseMessage> DownloadAsync(long attachment, TestWorkspace.Member member) => new AttachmentCalls(_workspace, member).DownloadAsync(attachment);

        /// <summary>Asks for the file to be saved, as the viewer's Download does.</summary>
        public Task<HttpResponseMessage> SaveAsync(long attachment) => new AttachmentCalls(_workspace, Owner).Client.GetAsync(AttachmentRoutes.DownloadPathOf(attachment), Ct);

        /// <summary>The link that an agent of the owner gets to the file.</summary>
        public async Task<AttachmentLink> LinkAsync(long attachment)
        {
            await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(Owner.Browser)).AccessToken);
            return await agent.ReadAsync<AttachmentLink>("get_attachment_link", new { attachmentId = attachment });
        }

        /// <summary>Puts the server's clock <paramref name="time" /> behind.</summary>
        public void TurnBack(TimeSpan time) => _workspace.Server.Clock.AdjustTime(TimeProvider.System.GetUtcNow() - time);

        /// <summary>Takes the file of an attachment out of the storage, as a file that was never moved to it.</summary>
        public async Task ForgetFileAsync(long attachment)
        {
            await using HasanaDbContext db = _workspace.OpenDatabase();
            string key = (await db.Attachments.Where(row => row.Id == attachment).Select(row => row.StorageKey).SingleAsync(Ct))!;
            await _workspace.Server.Services.GetRequiredService<IAttachmentStorage>().DeleteAsync(key, Ct);
        }

        public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();
    }

    /// <summary>The install configuration a server starts with, and the services a test puts in place of its own.</summary>
    private readonly record struct Setup(IReadOnlyDictionary<string, string?> Settings, Action<IServiceCollection> Replace);
}
