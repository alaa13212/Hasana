using System.Diagnostics;
using ActivityKind = Hasana.Domain.Activity.ActivityKind;
using Hasana.Application.Activity;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>How long a description diff takes when the descriptions are long or mention items with long names.</summary>
public sealed class DescriptionDiffSizeTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TimeSpan WINDOW = TimeSpan.FromMinutes(5);

    private static readonly string TIMINGS = Environment.GetEnvironmentVariable("DIFF_TIMINGS") ?? string.Empty;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Theory]
    [InlineData(600, "600 mentions")]
    [InlineData(1_200, "600,000 resolved characters")]
    [InlineData(5_000, "100,000 characters of mentions")]
    public async Task A_description_of_mentions_of_a_long_named_task_diffs_within_two_seconds(int mentions, string label)
    {
        long mentioned = await _mona.QuickAddAsync(_project, new string('n', 500));
        long other = await _mona.QuickAddAsync(_project, new string('m', 500));
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        string Text(bool isAfter) => string.Concat(Enumerable.Range(0, mentions).Select(number => $"[t](hasana:task/{(isAfter && number % 3 == 0 ? other : mentioned)}) "));
        await _mona.DescribeAsync(task, Text(false));
        _workspace.Server.Clock.Advance(WINDOW + TimeSpan.FromSeconds(1));
        await _mona.DescribeAsync(task, Text(true));
        ActivityView entry = (await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(task, Ct)).First(item => item.Kind == ActivityKind.DescriptionChanged);

        Stopwatch clock = Stopwatch.StartNew();
        DescriptionDiff diff = await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetDescriptionChangesAsync(task, entry.RevisionId!.Value, Ct);
        clock.Stop();

        Record($"{label}: {clock.Elapsed.TotalSeconds:F2}s, {diff.Lines.Count} lines");
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(2), $"Took {clock.Elapsed}.");
    }

    private static void Record(string line)
    {
        if (TIMINGS.Length > 0)
            File.AppendAllText(TIMINGS, line + Environment.NewLine);
    }
}
