using ActivityKind = Hasana.Domain.Activity.ActivityKind;
using Hasana.Application.Activity;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a description diff does when the descriptions are long or mention items with long names.</summary>
public sealed class DescriptionDiffSizeTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TimeSpan WINDOW = TimeSpan.FromMinutes(5);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Theory]
    [InlineData(600)]
    [InlineData(1_200)]
    [InlineData(3_900)]
    public async Task A_description_of_mentions_of_a_long_named_task_is_compared_as_whole_lines_with_no_word_search(int mentions)
    {
        long mentioned = await _mona.QuickAddAsync(_project, new string('n', 500));
        long other = await _mona.QuickAddAsync(_project, new string('m', 500));
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        string Text(bool isAfter) => string.Concat(Enumerable.Range(0, mentions).Select(number => $"[t](hasana:task/{(isAfter && number % 3 == 0 ? other : mentioned)}) "));
        await _mona.DescribeAsync(task, Text(false));
        _workspace.Server.Clock.Advance(WINDOW + TimeSpan.FromSeconds(1));
        await _mona.DescribeAsync(task, Text(true));
        ActivityView entry = (await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(task, Ct)).First(item => item.Kind == ActivityKind.DescriptionChanged);

        DescriptionDiff diff = await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetDescriptionChangesAsync(task, entry.RevisionId!.Value, Ct);

        Assert.Equal([DiffKind.Removed, DiffKind.Added], diff.Lines.Select(line => line.Kind));
        Assert.All(diff.Lines, line => Assert.All(line.Parts, part => Assert.Equal(line.Kind, part.Kind)));
    }
}
