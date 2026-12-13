using Hasana.Application.Attachments;
using Hasana.Infrastructure.Attachments;

namespace Hasana.Server.Apis.Tests;

/// <summary>What every <see cref="IAttachmentStorage" /> does, held by the local disk and by the one the tests run on.</summary>
public sealed class AttachmentStorageTests : IDisposable
{
    private const string KEY = "0f8fad5bd9cb469fa16570867728950e";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("hasana-attachments-");

    public void Dispose() => _folder.Delete(true);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task What_is_saved_is_read_back_until_it_is_deleted(bool isOnDisk)
    {
        IAttachmentStorage storage = Storage(isOnDisk);
        Assert.Null(await storage.OpenAsync(KEY, Ct));
        await storage.DeleteAsync(KEY, Ct);

        await storage.SaveAsync(KEY, new MemoryStream([1, 2, 3, 4]), Ct);

        await using (Stream content = (await storage.OpenAsync(KEY, Ct))!)
        {
            Assert.True(content.CanSeek);
            using MemoryStream read = new();
            await content.CopyToAsync(read, Ct);
            Assert.Equal([1, 2, 3, 4], read.ToArray());
        }

        await storage.DeleteAsync(KEY, Ct);
        Assert.Null(await storage.OpenAsync(KEY, Ct));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Nothing_is_kept_of_content_that_fails_part_way(bool isOnDisk)
    {
        IAttachmentStorage storage = Storage(isOnDisk);

        await Assert.ThrowsAnyAsync<Exception>(() => storage.SaveAsync(KEY, new LimitedStream(new MemoryStream(new byte[200_000]), 100_000), Ct));

        Assert.Null(await storage.OpenAsync(KEY, Ct));
        Assert.Empty(_folder.EnumerateFiles("*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Deleting_a_key_clears_what_an_interrupted_upload_left_on_disk()
    {
        IAttachmentStorage storage = Storage(true);
        await storage.SaveAsync(KEY, new MemoryStream([1]), Ct);
        FileInfo saved = Assert.Single(_folder.EnumerateFiles("*", SearchOption.AllDirectories));
        saved.MoveTo(saved.FullName + ".part");

        await storage.DeleteAsync(KEY, Ct);

        Assert.Empty(_folder.EnumerateFiles("*", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData("..\\..\\secrets")]
    [InlineData("../../etc/passwd")]
    [InlineData("photo.png")]
    public async Task The_disk_takes_no_key_that_could_name_a_path(string key) =>
        await Assert.ThrowsAsync<ArgumentException>(() => Storage(true).SaveAsync(key, new MemoryStream([1]), Ct));

    private IAttachmentStorage Storage(bool isOnDisk) =>
        isOnDisk ? new LocalAttachmentStorage(new AttachmentStorageSettings(_folder.FullName)) : new InMemoryAttachmentStorage();
}
