using System.Globalization;
using System.Text;
using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Extensions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Hasana.Server.Apis.Tests;

/// <summary>What every <see cref="IAttachmentStorage" /> does: local disk, S3, Azure Blob and the one the other tests run on.</summary>
[Collection(typeof(ObjectStorageCollection))]
public sealed class AttachmentStorageTests(ObjectStorageContainers containers) : IAsyncLifetime
{
    private const string DISPOSITION = "inline; filename=photo.png";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("hasana-attachments-");
    private readonly HttpClient _browser = new();

    public async ValueTask InitializeAsync() => await containers.Ready;

    public ValueTask DisposeAsync()
    {
        _browser.Dispose();
        _folder.Delete(true);
        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData(Backend.InMemory)]
    [InlineData(Backend.Disk)]
    [InlineData(Backend.S3)]
    [InlineData(Backend.AzureBlob)]
    public async Task What_is_saved_is_read_back_until_it_is_deleted(Backend backend)
    {
        IAttachmentStorage storage = Storage(backend);
        string key = NewKey();
        Assert.Null(await storage.OpenAsync(key, Ct));
        Assert.Null(await storage.FindAsync(Download(key), Ct));
        await storage.DeleteAsync(key, Ct);

        await storage.SaveAsync(key, new MemoryStream([1, 2, 3, 4]), Ct);

        await using (Stream content = (await storage.OpenAsync(key, Ct))!)
        {
            Assert.True(content.CanSeek);
            Assert.Equal([1, 2, 3, 4], await ReadAsync(content));
        }

        Assert.Equal([1, 2, 3, 4], await ReadAsync((await storage.FindAsync(Download(key), Ct))!));
        await storage.DeleteAsync(key, Ct);
        Assert.Null(await storage.OpenAsync(key, Ct));
        Assert.Null(await storage.FindAsync(Download(key), Ct));
    }

    [Theory]
    [InlineData(Backend.InMemory)]
    [InlineData(Backend.Disk)]
    [InlineData(Backend.S3)]
    [InlineData(Backend.AzureBlob)]
    public async Task A_file_of_many_parts_and_one_of_nothing_are_kept_whole(Backend backend)
    {
        IAttachmentStorage storage = Storage(backend);
        byte[] large = new byte[12 * 1024 * 1024];
        Random.Shared.NextBytes(large);
        string key = NewKey();
        string empty = NewKey();

        await storage.SaveAsync(key, new LimitedStream(new MemoryStream(large), large.Length), Ct);
        await storage.SaveAsync(empty, new LimitedStream(new MemoryStream([]), 1), Ct);

        byte[] read = await ReadAsync((await storage.FindAsync(Download(key), Ct))!);
        Assert.True(large.SequenceEqual(read));
        Assert.Empty(await ReadAsync((await storage.FindAsync(Download(empty), Ct))!));
    }

    [Theory]
    [InlineData(Backend.InMemory)]
    [InlineData(Backend.Disk)]
    [InlineData(Backend.S3)]
    [InlineData(Backend.AzureBlob)]
    public async Task A_small_copy_is_kept_beside_its_picture_and_can_be_made_again(Backend backend)
    {
        IAttachmentStorage storage = Storage(backend);
        string key = NewKey();
        string small = key.ToSmallCopyKey();
        await storage.SaveAsync(key, new MemoryStream([1, 2, 3, 4]), Ct);
        await storage.SaveAsync(small, new MemoryStream([5]), Ct);

        await storage.SaveAsync(small, new MemoryStream([6]), Ct);

        Assert.Equal([6], await ReadAsync((await storage.FindAsync(Download(small), Ct))!));
        Assert.Equal(key.ToStoredPath() + ".small", small.ToStoredPath());
        await storage.DeleteAsync(small, Ct);
        Assert.Null(await storage.OpenAsync(small, Ct));
        Assert.Equal([1, 2, 3, 4], await ReadAsync((await storage.FindAsync(Download(key), Ct))!));
    }

    [Theory]
    [InlineData(Backend.Disk, 200_000)]
    [InlineData(Backend.InMemory, 200_000)]
    [InlineData(Backend.S3, 200_000)]
    [InlineData(Backend.S3, 12 * 1024 * 1024)]
    [InlineData(Backend.AzureBlob, 200_000)]
    [InlineData(Backend.AzureBlob, 12 * 1024 * 1024)]
    public async Task Nothing_is_kept_of_content_that_fails_part_way(Backend backend, int length)
    {
        IAttachmentStorage storage = Storage(backend);
        string key = NewKey();

        await Assert.ThrowsAsync<RefusedException>(() => storage.SaveAsync(key, new LimitedStream(new MemoryStream(new byte[length]), length - 1), Ct));

        Assert.Null(await storage.OpenAsync(key, Ct));
        Assert.Empty(_folder.EnumerateFiles("*", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData(Backend.S3)]
    [InlineData(Backend.AzureBlob)]
    public async Task A_link_serves_one_file_as_it_is_named_for_an_hour_and_nothing_else(Backend backend)
    {
        IAttachmentStorage storage = Storage(backend);
        string key = NewKey();
        string other = NewKey();
        await storage.SaveAsync(key, new MemoryStream(Encoding.UTF8.GetBytes("mine")), Ct);
        await storage.SaveAsync(other, new MemoryStream(Encoding.UTF8.GetBytes("theirs")), Ct);
        DateTimeOffset before = TimeProvider.System.GetUtcNow();
        const string named = "attachment; filename=r_sum_.txt; filename*=UTF-8''r%C3%A9sum%C3%A9.txt";

        Uri link = ((AttachmentSignedLink)(await storage.FindAsync(new AttachmentDownload(key, "text/plain", named), Ct))!).Address;

        using HttpResponseMessage response = await _browser.GetAsync(link, Ct);
        Assert.Equal("mine", await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("text/plain", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("résumé.txt", response.Content.Headers.ContentDisposition!.FileNameStar);
        Assert.InRange(LifetimeOf(link, before), TimeSpan.FromMinutes(59), TimeSpan.FromMinutes(61));
        Assert.False((await _browser.GetAsync(new Uri(link.AbsoluteUri.Replace(key, other, StringComparison.Ordinal)), Ct)).IsSuccessStatusCode);
        Assert.False((await _browser.GetAsync(new Uri(link.GetLeftPart(UriPartial.Path)), Ct)).IsSuccessStatusCode);
    }

    [Fact]
    public async Task S3_signs_links_for_the_public_address()
    {
        Dictionary<string, string?> settings = new(containers.S3) { [S3StorageSettings.PUBLIC_URL_KEY] = "https://files.alnoor.example" };
        S3AttachmentStorage hidden = S3(settings);
        string key = NewKey();
        await hidden.SaveAsync(key, new MemoryStream([1]), Ct);

        Uri link = ((AttachmentSignedLink)(await hidden.FindAsync(Download(key), Ct))!).Address;

        Assert.Equal(("https", "files.alnoor.example"), (link.Scheme, link.Host));
    }

    [Fact]
    public async Task Azure_Blob_links_on_the_public_address_serve_the_file()
    {
        IAttachmentStorage storage = Storage(Backend.AzureBlob);
        string key = NewKey();
        await storage.SaveAsync(key, new MemoryStream([1, 2]), Ct);
        Uri account = AzureBlobStorageSettings.Read(ObjectStorageContainers.Configuration(containers.AzureBlob)).Account.Uri;
        UriBuilder reached = new(account) { Host = account.Host == "127.0.0.1" ? "localhost" : "127.0.0.1" };
        Dictionary<string, string?> settings = new(containers.AzureBlob) { [AzureBlobStorageSettings.PUBLIC_URL_KEY] = reached.Uri.AbsoluteUri };
        AzureBlobAttachmentStorage published = new(AzureBlobStorageSettings.Read(ObjectStorageContainers.Configuration(settings)), TimeProvider.System);

        Uri link = ((AttachmentSignedLink)(await published.FindAsync(Download(key), Ct))!).Address;

        Assert.Equal(reached.Host, link.Host);
        Assert.Equal([1, 2], await _browser.GetByteArrayAsync(link, Ct));
    }

    [Fact]
    public async Task A_link_on_the_public_address_serves_the_file()
    {
        Uri store = new(containers.S3[S3StorageSettings.SERVICE_URL_KEY]!);
        UriBuilder reached = new(store) { Host = store.Host == "127.0.0.1" ? "localhost" : "127.0.0.1" };
        Dictionary<string, string?> settings = new(containers.S3) { [S3StorageSettings.PUBLIC_URL_KEY] = reached.Uri.AbsoluteUri };
        S3AttachmentStorage storage = S3(settings);
        string key = NewKey();
        await storage.SaveAsync(key, new MemoryStream([1, 2]), Ct);

        Uri link = ((AttachmentSignedLink)(await storage.FindAsync(Download(key), Ct))!).Address;

        Assert.Equal(reached.Host, link.Host);
        Assert.Equal([1, 2], await _browser.GetByteArrayAsync(link, Ct));
    }

    [Fact]
    public async Task Deleting_a_key_clears_what_an_interrupted_upload_left_on_disk()
    {
        IAttachmentStorage storage = Storage(Backend.Disk);
        string key = NewKey();
        await storage.SaveAsync(key, new MemoryStream([1]), Ct);
        FileInfo saved = Assert.Single(_folder.EnumerateFiles("*", SearchOption.AllDirectories));
        saved.MoveTo(saved.FullName + ".part");

        await storage.DeleteAsync(key, Ct);

        Assert.Empty(_folder.EnumerateFiles("*", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData("..\\..\\secrets")]
    [InlineData("../../etc/passwd")]
    [InlineData("photo.png")]
    public async Task No_storage_takes_a_key_that_could_name_a_path(string key)
    {
        foreach (Backend backend in new[] { Backend.Disk, Backend.S3, Backend.AzureBlob })
            await Assert.ThrowsAsync<ArgumentException>(() => Storage(backend).SaveAsync(key, new MemoryStream([1]), Ct));
    }

    /// <summary>How long after <paramref name="signedAt" /> a signed link stops working, as the link itself says.</summary>
    private static TimeSpan LifetimeOf(Uri link, DateTimeOffset signedAt)
    {
        Dictionary<string, string> query = link.Query.TrimStart('?').Split('&').Select(part => part.Split('=', 2)).ToDictionary(part => part[0], part => Uri.UnescapeDataString(part[1]));
        return query.TryGetValue("X-Amz-Expires", out string? seconds)
            ? TimeSpan.FromSeconds(int.Parse(seconds, CultureInfo.InvariantCulture))
            : DateTimeOffset.Parse(query["se"], CultureInfo.InvariantCulture) - signedAt;
    }

    private static string NewKey() => Guid.NewGuid().ToString("N");

    private static AttachmentDownload Download(string key) => new(key, "image/png", DISPOSITION);

    private static async Task<byte[]> ReadAsync(Stream content)
    {
        using MemoryStream read = new();
        await content.CopyToAsync(read, Ct);
        return read.ToArray();
    }

    /// <summary>The bytes a browser is given from <paramref name="source" />, through its link when it has one.</summary>
    private async Task<byte[]> ReadAsync(AttachmentSourceBase source)
    {
        if (source is AttachmentSignedLink link)
            return await _browser.GetByteArrayAsync(link.Address, Ct);

        await using Stream content = ((AttachmentStream)source).Content;
        return await ReadAsync(content);
    }

    private S3AttachmentStorage S3(IReadOnlyDictionary<string, string?> settings) =>
        new(S3StorageSettings.Read(ObjectStorageContainers.Configuration(settings)), TimeProvider.System, NullLogger<S3AttachmentStorage>.Instance);

    private IAttachmentStorage Storage(Backend backend) => backend switch
    {
        Backend.Disk => new LocalAttachmentStorage(new AttachmentStorageSettings(_folder.FullName)),
        Backend.S3 => S3(containers.S3),
        Backend.AzureBlob => new AzureBlobAttachmentStorage(AzureBlobStorageSettings.Read(ObjectStorageContainers.Configuration(containers.AzureBlob)), TimeProvider.System),
        _ => new InMemoryAttachmentStorage(),
    };

    /// <summary>The storage a test runs against.</summary>
    public enum Backend
    {
        InMemory,
        Disk,
        S3,
        AzureBlob,
    }
}
