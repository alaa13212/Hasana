using System.Diagnostics;
using System.Text;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>Files made to keep the server busy, opened on a server of their own.</summary>
public sealed class HostileTextTests(PostgresContainer postgres)
{
    /// <summary>How many comments with coloured code are written and read beside each file.</summary>
    private const int OTHER_READS = 3;

    private static readonly (string Name, string Part, bool IsLines)[] FILES =
    [
        ("nested.cs", "{[(<", true),
        ("nested.ts", "${(`", false),
        ("links.md", "[a](", false),
        ("quotes.md", "> ", false),
        ("tags.cs", "<a", false),
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Files_made_to_exhaust_the_highlighter_end_in_plain_text_in_time_and_hold_up_nobody()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Lead));
        long project = await mona.CreateProjectAsync("Spring release", art);
        long task = await mona.QuickAddAsync(project, "Sketch the hero");
        IAttachmentTextService texts = workspace.Server.Api<IAttachmentTextService>(mona.Browser);
        AttachmentCalls files = new(workspace, mona);
        ICommentService comments = workspace.Server.Api<ICommentService>(mona.Browser);
        long other = await mona.QuickAddAsync(project, "Another task");
        await ReadColouredAsync(comments, other);

        foreach ((string name, string part, bool isLines) in FILES)
        {
            string content = string.Concat(Enumerable.Repeat(isLines ? part + "\n" : string.Concat(Enumerable.Repeat(part, 400)) + "\n", 500));
            long hostile = await files.UploadAsync(new AttachmentPlace { TaskId = task }, (name, new ByteArrayContent(Encoding.UTF8.GetBytes(content))));
            Stopwatch watch = Stopwatch.StartNew();

            Task<AttachmentText>[] reads = Enumerable.Range(0, 3).Select(_ => texts.GetTextAsync(hostile, Ct)).ToArray();
            for (int i = 0; i < OTHER_READS; i++)
                await ReadColouredAsync(comments, other);

            TimeSpan answered = watch.Elapsed;
            AttachmentText[] shown = await Task.WhenAll(reads);

            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"{name} took {watch.Elapsed}.");
            Assert.True(answered < TimeSpan.FromSeconds(4), $"Beside {name} the colours of comments took {answered}.");
            Assert.All(shown, text => Assert.Equal((AttachmentTextState.Shown, content), (text.State, text.Source)));
        }
    }

    [Fact]
    public async Task Tables_one_person_opens_many_times_take_a_place_before_they_are_read_and_leave_one_for_others()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Lead));
        TestWorkspace.Member omar = await workspace.AddPersonAsync("Omar Salem");
        AttachmentPlace place = new() { TaskId = await mona.QuickAddAsync(await mona.CreateProjectAsync("Spring release", art), "Sketch the hero") };
        AttachmentCalls files = new(workspace, mona);
        long silent = await files.UploadAsync(place, ("silent.csv", new ByteArrayContent("a,b\n1,2"u8.ToArray())));
        InMemoryAttachmentStorage storage = workspace.Server.Files;
        storage.SilentKey = storage.Keys.Single();
        long other = await files.UploadAsync(place, ("other.csv", new ByteArrayContent("a,b\n1,2"u8.ToArray())));
        int opened = storage.Opens;

        Task<AttachmentText>[] reads = Enumerable.Range(0, 5).Select(_ => workspace.Server.Api<IAttachmentTextService>(mona.Browser).GetTextAsync(silent, Ct)).ToArray();
        await CodeWaits.UntilAsync(() => Task.FromResult(storage.Opens == opened + 2));
        AttachmentText shown = await workspace.Server.Api<IAttachmentTextService>(omar.Browser).GetTextAsync(other, Ct);

        Assert.Equal((AttachmentTextState.Shown, opened + 3), (shown.State, storage.Opens));
        Assert.InRange(storage.LongestBuffer, 1, 100);
        Assert.All(await Task.WhenAll(reads), text => Assert.Equal(new AttachmentText(AttachmentTextState.TimedOut), text));
    }

    /// <summary>Adds a comment with a code block to <paramref name="task" /> and reads its comments until every block has its colours.</summary>
    private static async Task ReadColouredAsync(ICommentService comments, long task)
    {
        await comments.AddCommentAsync(new NewCommentForm { TaskId = task, Body = $"```cs\nint a; // {Guid.NewGuid()}\n```" }, Ct);
        await CodeWaits.UntilAsync(async () => (await comments.GetCommentsAsync(task, Ct)).All(comment => comment.BodyHtml.Contains("code-keyword", StringComparison.Ordinal)));
    }
}
