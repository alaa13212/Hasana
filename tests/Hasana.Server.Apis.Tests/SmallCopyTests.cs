using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Domain.Jobs;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The small copies of pictures that lists of attachments show.</summary>
public sealed class SmallCopyTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly byte[] PICTURE = TestPictures.Png(800, 400);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeClamAv _clamAv = new();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync() => await SeedAsync(await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkers));

    public async ValueTask DisposeAsync()
    {
        await _workspace.DisposeAsync();
        _clamAv.Dispose();
    }

    [Theory]
    [InlineData("drawing.svg")]
    [InlineData("photo.avif")]
    [InlineData("take.mp4")]
    [InlineData("brief.pdf")]
    [InlineData("notes.docx")]
    public async Task A_file_of_another_kind_gets_none(string name)
    {
        await UploadAsync(name, PICTURE);

        Assert.Empty(await CopyJobsAsync());
    }

    private async Task SeedAsync(TestWorkspace workspace)
    {
        _workspace = workspace;
        long art = await _workspace.CreateTeamAsync("Art");
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        await _workspace.AddPersonToAsync("Omar Salem", (engineering, TeamRole.Lead));
        _project = await _mona.CreateProjectAsync("Reorganisation", (art, ItemVisibility.Private));
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    private AttachmentCalls Files(TestWorkspace.Member member) => new(_workspace, member);

    private Task<long> UploadAsync(string name, byte[] content) => Files(_mona).UploadAsync(new AttachmentPlace { TaskId = _task }, (name, new ByteArrayContent(content)));

    private async Task<List<Job>> CopyJobsAsync()
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        return await db.Jobs.AsNoTracking().Where(job => job.Type == JobRunner<MakeSmallCopy>.Type).ToListAsync(Ct);
    }
}
