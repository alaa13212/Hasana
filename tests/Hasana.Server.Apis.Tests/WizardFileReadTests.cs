using System.Text;
using Hasana.Domain.Attachments;
using Hasana.Infrastructure.WizardRounds;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using StoredFiles = Hasana.Infrastructure.WizardRounds.WizardFiles;

namespace Hasana.Server.Apis.Tests;

/// <summary>How the files of a task that may hold Wizard rounds are read from the storage.</summary>
public sealed class WizardFileReadTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Many_files_are_read_a_few_at_a_time_and_a_failed_one_not_again_at_once()
    {
        const int files = 9;
        const int atATime = 4;
        InMemoryAttachmentStorage storage = new() { IsSilent = true };
        FakeTimeProvider clock = new(HasanaServer.START);
        using StoredFiles reads = new(storage, clock, NullLogger<StoredFiles>.Instance);
        List<Attachment> attachments = new();
        for (int id = 1; id <= files; id++)
        {
            attachments.Add(new Attachment { Id = id, StorageKey = $"file-{id}", Size = WizardFiles.ROUND.Length });
            await storage.SaveAsync($"file-{id}", new MemoryStream(Encoding.UTF8.GetBytes(WizardFiles.ROUND)), Ct);
        }

        Task<StoredWizardFile?[]>[] readers = [ReadAllAsync(), ReadAllAsync()];
        await Task.Delay(TimeSpan.FromMilliseconds(300), TimeProvider.System, Ct);
        Assert.Equal(atATime, storage.Opens);

        storage.IsSilent = false;
        storage.IsFailing = true;
        while (!readers.All(reader => reader.IsCompleted) || storage.Opens < files)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, Ct);
        }

        await Task.Delay(TimeSpan.FromMilliseconds(100), TimeProvider.System, Ct);
        Assert.All(await ReadAllAsync(), Assert.Null);
        Assert.Equal(files, storage.Opens);

        storage.IsFailing = false;
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.All(await ReadAllAsync(), Assert.NotNull);

        Task<StoredWizardFile?[]> ReadAllAsync() => Task.WhenAll(attachments.Select(attachment => reads.FindAsync(attachment, Ct)));
    }
}
