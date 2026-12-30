using Hasana.Application.Comments;
using Hasana.Application.Import;
using Hasana.Application.Likes;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.Import;
using Hasana.Domain.Likes;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Whose comments the imported ones are when Asana does not say who wrote them.</summary>
public sealed class AsanaCommentAuthorImportTests(PostgresContainer postgres) : AsanaImportTestsBase(postgres)
{
    private static readonly ActorSummary NOBODY = new(null, string.Empty, ActorKind.Person) { IsNamed = false };

    private ICommentService Comments => Workspace.Server.Api<ICommentService>(Workspace.Admin.Browser);

    [Fact]
    public async Task A_comment_whose_author_Asana_does_not_name_is_nobodys_and_its_task_is_reported_once()
    {
        Crawl.Fill("1001", """[{"gid":"2100","name":"Write copy","num_subtasks":0},{"gid":"2101","name":"Film","num_subtasks":0}]""");
        Crawl.Asana.Changed["tasks/2100/stories"] = """
            {"data":[{"gid":"4001","type":"comment","text":"I approve this","created_by":null,"created_at":"2025-02-01T09:00:00.000Z"},
            {"gid":"4002","type":"comment","text":"Ship it","created_at":"2025-02-02T09:00:00.000Z"},
            {"gid":"4003","type":"comment","text":"On it","created_by":{"gid":"600","name":"Lina Haddad"},"created_at":"2025-02-03T09:00:00.000Z"},
            {"gid":"4004","type":"comment","text":"Good luck","created_by":{"gid":"699","name":"Omar Said"},"created_at":"2025-02-04T09:00:00.000Z"}]}
            """;

        long task = await ImportAsync("2100");

        IReadOnlyList<CommentView> comments = await Comments.GetCommentsAsync(task, Ct);
        Assert.Equal([NOBODY, NOBODY], comments.Take(2).Select(comment => comment.Author));
        Assert.Equal(["Lina Haddad", "Omar Said"], comments.Skip(2).Select(comment => comment.Author.Name));
        Assert.All(comments, comment => Assert.False(comment.IsOwn));
        Assert.Equal([("Spring release", "Write copy")], await ReportedAsync());
    }

    [Fact]
    public async Task Whoever_started_the_import_may_like_a_comment_without_an_author_but_not_delete_it()
    {
        Crawl.Fill("1001", """[{"gid":"2100","name":"Write copy","num_subtasks":0}]""");
        Crawl.Asana.Changed["tasks/2100/stories"] = """{"data":[{"gid":"4001","type":"comment","text":"I approve this","created_by":null,"created_at":"2025-02-01T09:00:00.000Z"}]}""";
        long task = await ImportAsync("2100");
        long comment = Assert.Single(await Comments.GetCommentsAsync(task, Ct)).Id;

        await TestWorkspace.AssertRefusedAsync(Refusal.CommentChangeNotAllowed, () => Comments.DeleteCommentAsync(comment, Ct));
        await Workspace.Server.Api<ILikeService>(Workspace.Admin.Browser).SetLikeAsync(new LikeForm { Kind = LikedKind.Comment, ItemId = comment, IsLiked = true }, Ct);

        CommentView liked = Assert.Single(await Comments.GetCommentsAsync(task, Ct));
        Assert.Equal((NOBODY, true), (liked.Author, liked.Likes!.IsLiked));
    }

    [Fact]
    public async Task A_comment_of_an_approval_without_an_author_is_nobodys_on_the_parent_task_too()
    {
        Crawl.Staff([("600", "Lina Haddad", Lead.Email), ("601", "Nour Aziz", "nour@example.com")]);
        Crawl.Fill("1001", """[{"gid":"2100","name":"Write copy","num_subtasks":1}]""");
        Crawl.Asana.Changed["tasks/2100/subtasks"] = """
            {"data":[{"gid":"2120","name":"Sign off the copy","resource_subtype":"approval","approval_status":"approved","num_subtasks":0,"assignee":{"gid":"601","name":"Nour Aziz"}}]}
            """;
        Crawl.Asana.Changed["tasks/2100/stories"] = """{"data":[{"gid":"4001","type":"comment","text":"First draft","created_by":null,"created_at":"2025-02-01T09:00:00.000Z"}]}""";
        Crawl.Asana.Changed["tasks/2120/stories"] = """{"data":[{"gid":"4002","type":"comment","text":"Approved by me","created_by":null,"created_at":"2025-02-02T09:00:00.000Z"}]}""";

        long task = await ImportAsync("2100");

        IReadOnlyList<CommentView> comments = await Comments.GetCommentsAsync(task, Ct);
        Assert.Contains("Sign off the copy", comments[1].BodyHtml);
        Assert.Equal([NOBODY, NOBODY], comments.Select(comment => comment.Author));
        Assert.Equal([("Spring release", "Write copy")], await ReportedAsync());
    }

    /// <summary>Crawls and imports everything as the workspace admin; the id of the task <paramref name="gid" />.</summary>
    private async Task<long> ImportAsync(string gid)
    {
        await Crawl.CrawlAsync();
        await Crawl.LoadEverythingAsync();
        await using HasanaDbContext db = Workspace.OpenDatabase();
        return await db.Tasks.Where(task => task.AsanaGid == gid).Select(task => task.Id).SingleAsync(Ct);
    }

    /// <summary>The project and the task of each entry of the report about comments without an author, each of which links to its task.</summary>
    private async Task<IEnumerable<(string Project, string? Task)>> ReportedAsync()
    {
        ImportReportView report = await Crawl.ReportAsync();
        List<ImportReportRow> reported = report.Entries.Where(entry => entry.Kind == ImportReportKind.CommentAuthorMissing).ToList();
        Assert.All(reported, entry => Assert.NotNull(entry.Task?.Path));
        return reported.Select(entry => (entry.SourceName, entry.Subject));
    }
}
