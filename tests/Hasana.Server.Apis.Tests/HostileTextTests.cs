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

    /// <summary>How much of one person's work on files holds or waits for a place.</summary>
    private const int MAX_WORK = 12;

    /// <summary>The time within which three reads of a hostile file end, two rounds of work of 8 seconds each and time to spare.</summary>
    private static readonly TimeSpan READS_LIMIT = TimeSpan.FromSeconds(60);

    /// <summary>The time within which other reads end, less than a hostile file may hold its place.</summary>
    private static readonly TimeSpan OTHER_READS_LIMIT = TimeSpan.FromSeconds(7);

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

            Assert.True(watch.Elapsed < READS_LIMIT, $"{name} took {watch.Elapsed}.");
            Assert.True(answered < OTHER_READS_LIMIT, $"Beside {name} the colours of comments took {answered}.");
            Assert.All(shown, text => Assert.Equal((AttachmentTextState.Shown, content), (text.State, text.Source)));
        }
    }

    [Fact]
    public async Task Tables_one_person_opens_many_times_take_a_place_before_they_are_read_and_leave_one_for_others()
    {
        await using SilentTable table = await SilentTable.StartAsync(postgres);
        long other = await table.UploadAsync("other.csv", "a,b\n1,2");
        int opened = table.Storage.Opens;

        Task<AttachmentText>[] reads = table.Read(5);
        await CodeWaits.UntilAsync(() => Task.FromResult(table.Storage.Opens == opened + 2));
        AttachmentText shown = await table.ReadAsOmarAsync(other);

        Assert.Equal((AttachmentTextState.Shown, opened + 3), (shown.State, table.Storage.Opens));
        Assert.InRange(table.Storage.LongestBuffer, 1, 100);
        await table.TimeOutAsync(reads);
        Assert.Equal(AttachmentTextState.Shown, (await table.ReadAsync(other)).State);
    }

    [Fact]
    public async Task A_table_that_waits_long_for_its_persons_own_files_is_read_once_a_place_is_free()
    {
        await using SilentTable table = await SilentTable.StartAsync(postgres);
        long other = await table.UploadAsync("other.csv", "a,b\n1,2");
        int opened = table.Storage.Opens;
        Task<AttachmentText>[] reads = table.Read(2);
        await CodeWaits.UntilAsync(() => Task.FromResult(table.Storage.Opens == opened + 2));

        Task<AttachmentText> waiting = table.ReadAsync(other);
        await Task.Delay(TimeSpan.FromSeconds(11), TimeProvider.System, Ct);
        await table.TimeOutAsync(reads);

        Assert.Equal(AttachmentTextState.Shown, (await waiting).State);
    }

    [Theory]
    [InlineData("notes.txt")]
    [InlineData("Player.cs")]
    public async Task Text_and_code_show_without_colours_when_their_reader_gets_no_place(string name)
    {
        const string content = "public class Player;";
        await using SilentTable table = await SilentTable.StartAsync(postgres);
        long file = await table.UploadAsync(name, content);
        Task<AttachmentText>[] reads = table.Read(MAX_WORK + 1);
        await Task.WhenAny(reads);

        AttachmentText shown = await table.ReadAsync(file);

        Assert.Equal((AttachmentTextState.Shown, content), (shown.State, shown.Source));
        Assert.DoesNotContain("code-", shown.Html, StringComparison.Ordinal);
        await table.TimeOutAsync(reads);
    }

    /// <summary>Adds a comment with a code block to <paramref name="task" /> and reads its comments until every block has its colours.</summary>
    private static async Task ReadColouredAsync(ICommentService comments, long task)
    {
        await comments.AddCommentAsync(new NewCommentForm { TaskId = task, Body = $"```cs\nint a; // {Guid.NewGuid()}\n```" }, Ct);
        await CodeWaits.UntilAsync(async () => (await comments.GetCommentsAsync(task, Ct)).All(comment => comment.BodyHtml.Contains("code-keyword", StringComparison.Ordinal)));
    }

    /// <summary>A table of Mona's whose content opens and never answers, on a server of its own.</summary>
    private sealed class SilentTable : IAsyncDisposable
    {
        /// <summary>Longer than the storage may take over one file.</summary>
        private static readonly TimeSpan PAST_READ_LIMIT = TimeSpan.FromSeconds(11);

        private readonly TestWorkspace _workspace;
        private readonly TestWorkspace.Member _mona;
        private readonly TestWorkspace.Member _omar;
        private readonly long _task;
        private long _id;

        public InMemoryAttachmentStorage Storage => _workspace.Server.Files;

        private SilentTable(TestWorkspace workspace, (TestWorkspace.Member Mona, TestWorkspace.Member Omar) people, long task)
        {
            _workspace = workspace;
            (_mona, _omar) = people;
            _task = task;
        }

        public static async Task<SilentTable> StartAsync(PostgresContainer postgres)
        {
            TestWorkspace workspace = await TestWorkspace.StartIsolatedAsync(postgres);
            long art = await workspace.CreateTeamAsync("Art");
            TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Lead));
            TestWorkspace.Member omar = await workspace.AddPersonAsync("Omar Salem");
            long task = await mona.QuickAddAsync(await mona.CreateProjectAsync("Spring release", art), "Sketch the hero");
            SilentTable table = new(workspace, (mona, omar), task);
            table._id = await table.UploadAsync("silent.csv", "a,b\n1,2");
            table.Storage.SilentReadKey = table.Storage.Keys.Single();
            return table;
        }

        public ValueTask DisposeAsync() => _workspace.DisposeAsync();

        public Task<long> UploadAsync(string name, string content) =>
            new AttachmentCalls(_workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = _task }, (name, new ByteArrayContent(Encoding.UTF8.GetBytes(content))));

        /// <summary>Mona opens the table <paramref name="times" /> times at once.</summary>
        public Task<AttachmentText>[] Read(int times) => Enumerable.Range(0, times).Select(_ => ReadAsync(_id)).ToArray();

        public Task<AttachmentText> ReadAsync(long file) => ReadAsync(_mona, file);

        public Task<AttachmentText> ReadAsOmarAsync(long file) => ReadAsync(_omar, file);

        /// <summary>Moves the clock until all of <paramref name="reads" /> gave up on the storage.</summary>
        public async Task TimeOutAsync(Task<AttachmentText>[] reads)
        {
            await CodeWaits.UntilAsync(() =>
            {
                _workspace.Server.Clock.Advance(PAST_READ_LIMIT);
                return Task.FromResult(reads.All(read => read.IsCompleted));
            });
            Assert.All(await Task.WhenAll(reads), text => Assert.Equal(new AttachmentText(AttachmentTextState.TimedOut), text));
        }

        private Task<AttachmentText> ReadAsync(TestWorkspace.Member member, long file) => _workspace.Server.Api<IAttachmentTextService>(member.Browser).GetTextAsync(file, Ct);
    }
}
