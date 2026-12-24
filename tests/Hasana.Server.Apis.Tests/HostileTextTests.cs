using System.Diagnostics;
using System.Text;
using Hasana.Application.Attachments;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>Files made to keep the server busy, opened on a server of their own.</summary>
public sealed class HostileTextTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("nested.cs", "{[(<", true)]
    [InlineData("nested.ts", "${(`", false)]
    [InlineData("links.md", "[a](", false)]
    [InlineData("quotes.md", "> ", false)]
    [InlineData("tags.cs", "<a", false)]
    public async Task A_file_made_to_exhaust_the_highlighter_ends_in_plain_text_in_time_and_holds_up_nobody(string name, string part, bool isLines)
    {
        await using TestWorkspace workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Lead));
        long task = await mona.QuickAddAsync(await mona.CreateProjectAsync("Spring release", art), "Sketch the hero");
        IAttachmentTextService texts = workspace.Server.Api<IAttachmentTextService>(mona.Browser);
        AttachmentCalls files = new(workspace, mona);
        string content = string.Concat(Enumerable.Repeat(isLines ? part + "\n" : string.Concat(Enumerable.Repeat(part, 400)) + "\n", 500));
        long hostile = await files.UploadAsync(new AttachmentPlace { TaskId = task }, (name, new ByteArrayContent(Encoding.UTF8.GetBytes(content))));
        await texts.GetTextAsync(await files.UploadAsync(new AttachmentPlace { TaskId = task }, "warm.cs"), Ct);
        await mona.Tasks.GetTaskAsync(task, Ct);
        Stopwatch watch = Stopwatch.StartNew();

        Task<AttachmentText>[] reads = Enumerable.Range(0, 3).Select(_ => texts.GetTextAsync(hostile, Ct)).ToArray();
        await mona.Tasks.GetTaskAsync(task, Ct);
        TimeSpan other = watch.Elapsed;
        AttachmentText[] shown = await Task.WhenAll(reads);

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"Took {watch.Elapsed}.");
        Assert.True(other < TimeSpan.FromSeconds(4), $"Another request took {other}.");
        Assert.All(shown, text => Assert.Equal((AttachmentTextState.Shown, content), (text.State, text.Source)));
    }
}
