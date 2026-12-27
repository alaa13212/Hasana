using System.Net;
using Hasana.Application.Attachments;
using Hasana.Application.Deletion;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

public sealed class KeyResourceTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _project;

    private IDeletionService Deletion => _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkers);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Whoever_works_on_the_team_adds_files_and_links_and_every_reader_opens_them()
    {
        long brief = await Files(_mona).UploadAsync(Place(_project), "brief.pdf");
        long board = await Files(_mona).Service.AddLinkAsync(new NewLinkForm { Place = Place(_project), Url = "https://figma.com/board", Name = "Board" }, Ct);

        IReadOnlyList<AttachmentView> seen = await ResourcesAsync(_omar);

        Assert.Equal([(brief, "brief.pdf", false), (board, "Board", false)], seen.Select(file => (file.Id, file.Name, file.CanRemove)));
        Assert.All(await ResourcesAsync(_mona), file => Assert.True(file.CanRemove));
        Assert.Equal(HttpStatusCode.OK, await Files(_omar).DownloadStatusAsync(brief));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Files(_omar).UploadAsync(Place(_project), "mine.png"));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Files(_omar).Service.RemoveAsync(brief, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidLink,
            () => Files(_mona).Service.AddLinkAsync(new NewLinkForm { Place = Place(_project), Url = "file:///etc/passwd" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment,
            () => Files(_mona).UploadAsync(new AttachmentPlace { ProjectId = _project, IsForComment = true }, "mine.png"));
    }

    [Fact]
    public async Task Those_who_may_not_read_the_project_do_not_reach_its_Key_resources()
    {
        long brief = await Files(_mona).UploadAsync(Place(_project), "brief.pdf");

        await _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _project, Visibility = ItemVisibility.Private }, Ct);

        Assert.Equal(HttpStatusCode.NotFound, await Files(_omar).DownloadStatusAsync(brief));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAttachment, () => Files(_omar).Service.RemoveAsync(brief, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Files(_omar).UploadAsync(Place(_project), "mine.png"));
    }

    [Fact]
    public async Task Changes_are_in_the_Project_activity_and_an_admin_restores_one_taken_off()
    {
        long brief = await Files(_mona).UploadAsync(Place(_project), "brief.pdf");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await Files(_mona).Service.RemoveAsync(brief, Ct);

        Assert.Empty(await ResourcesAsync(_mona));
        DeletedItem row = Assert.Single(await Deletion.GetDeletedAsync(Ct));
        Assert.Equal(("brief.pdf", "Spring release"), (row.Name, row.WithinName));

        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await Deletion.RestoreAsync(Item(brief), Ct);

        Assert.Equal(brief, Assert.Single(await ResourcesAsync(_mona)).Id);
        IReadOnlyList<ProjectActivityView> activity = await _workspace.Server.Api<IProjectOverviewService>(_mona.Browser).GetActivityAsync(_project, Ct);
        Assert.Equal(
            [(ProjectActivityKind.KeyResourceRestored, null, "brief.pdf"), (ProjectActivityKind.KeyResourceRemoved, "brief.pdf", null), (ProjectActivityKind.KeyResourceAdded, null, "brief.pdf"), (ProjectActivityKind.Made, null, null)],
            activity.Select(entry => (entry.Kind, entry.FromLabelOrName, entry.ToLabelOrName)));
    }

    [Fact]
    public async Task A_purged_Key_resource_loses_its_content()
    {
        long brief = await Files(_mona).UploadAsync(Place(_project), "brief.pdf");
        await Files(_mona).Service.RemoveAsync(brief, Ct);

        await Deletion.PurgeAsync(Item(brief), Ct);
        await ReleasedAsync();

        Assert.Empty(await Deletion.GetDeletedAsync(Ct));
    }

    [Fact]
    public async Task A_deleted_project_keeps_its_Key_resources_until_it_is_purged()
    {
        long brief = await Files(_mona).UploadAsync(Place(_project), "brief.pdf");
        long board = await Files(_mona).UploadAsync(Place(_project), "board.pdf");
        await Files(_mona).Service.RemoveAsync(board, Ct);
        DeletedItemForm project = new() { Kind = DeletedKind.Project, Id = _project };
        await _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser).DeleteProjectAsync(_project, Ct);

        Assert.Equal(HttpStatusCode.NotFound, await Files(_mona).DownloadStatusAsync(brief));
        DeletedItem gone = Assert.Single(await Deletion.GetDeletedAsync(Ct), item => item.Kind == DeletedKind.Attachment);
        Assert.Equal(DeletedKind.Project, gone.DeletedWithin?.Kind);
        await TestWorkspace.AssertRefusedAsync(Refusal.DeletedWithin, () => Deletion.RestoreAsync(Item(board), Ct));

        await Deletion.PurgeAsync(project, Ct);

        await ReleasedAsync();
    }

    private static AttachmentPlace Place(long projectId) => new() { ProjectId = projectId };

    private static DeletedItemForm Item(long attachmentId) => new() { Kind = DeletedKind.Attachment, Id = attachmentId };

    private AttachmentCalls Files(TestWorkspace.Member member) => new(_workspace, member);

    private async Task<IReadOnlyList<AttachmentView>> ResourcesAsync(TestWorkspace.Member member) =>
        (await _workspace.Server.Api<IProjectOverviewService>(member.Browser).GetOverviewAsync(_project, Ct)).KeyResources;

    /// <summary>Lets the job worker run until no file is kept.</summary>
    private async Task ReleasedAsync()
    {
        for (int step = 0; step < 200 && _workspace.Server.Files.Keys.Count > 0; step++)
        {
            _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(30));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        Assert.Empty(_workspace.Server.Files.Keys);
    }
}
