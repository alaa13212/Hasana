using Hasana.Application.Activity;
using Hasana.Application.Deletion;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

public sealed class SubtaskHistoryTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _engineering;
    private long _parent;
    private long _followed;
    private long _sibling;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Lead));
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _omar = await _workspace.AddPersonToAsync("Omar Haddad", (_engineering, TeamRole.Lead));
        long project = await _mona.CreateProjectAsync("Reorg", (_art, ItemVisibility.Private));
        _parent = await _mona.QuickAddAsync(project, "Plan the launch");
        _followed = await AddSubtaskAsync("Sketch the hero");
        _sibling = await AddSubtaskAsync("Print the posters");
        await _mona.DescribeAsync(_followed, $"Ask [@x](hasana:person/{_omar.Id})");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_follower_of_one_subtask_sees_no_entry_about_its_siblings_in_the_history_of_the_parent()
    {
        await ChangeAsync(_followed);
        await ChangeAsync(_sibling);

        IReadOnlyList<ActivityView> history = await HistoryAsync(_omar);

        Assert.Equal(
            [
                (ActivityKind.Created, null, null),
                (ActivityKind.SubtaskAdded, null, "Sketch the hero"),
                (ActivityKind.SubtaskSectionAdded, null, "Ink"),
                (ActivityKind.SubtaskMoved, null, "Sketch the hero"),
                (ActivityKind.SubtaskSectioned, "Sketch the hero", "Ink"),
                (ActivityKind.SubtaskSectioned, "Sketch the hero", null),
                (ActivityKind.SubtaskDeleted, "Sketch the hero", null),
                (ActivityKind.SubtaskRestored, null, "Sketch the hero"),
                (ActivityKind.SubtaskSectionAdded, null, "Ink"),
            ],
            history.Select(entry => (entry.Kind, entry.From, entry.To)));
    }

    [Fact]
    public async Task A_follower_of_one_subtask_sees_no_entry_about_a_deleted_subtask_even_one_they_followed()
    {
        long gone = await AddSubtaskAsync("Fold the flyers");
        await _mona.DescribeAsync(gone, $"Ask [@x](hasana:person/{_omar.Id})");
        Assert.Contains(await HistoryAsync(_omar), entry => entry.To == "Fold the flyers");

        await Deletion(_mona).DeleteTaskAsync(gone, Ct);
        await Deletion(_mona).DeleteTaskAsync(_sibling, Ct);

        Assert.Equal([(ActivityKind.Created, null), (ActivityKind.SubtaskAdded, "Sketch the hero")], (await HistoryAsync(_omar)).Select(entry => (entry.Kind, entry.From ?? entry.To)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reader_of_the_parent_in_their_own_right_keeps_every_name_there_also_of_deleted_and_purged_subtasks(bool isPurged)
    {
        await _mona.DescribeAsync(_parent, $"Ask [@x](hasana:person/{_omar.Id})");
        await Deletion(_mona).DeleteTaskAsync(_sibling, Ct);
        if (isPurged)
            await Deletion(_workspace.Admin).PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = _sibling }, Ct);

        foreach (TestWorkspace.Member reader in new[] { _mona, _omar })
        {
            IReadOnlyList<ActivityView> history = await HistoryAsync(reader);
            Assert.Contains(history, entry => (entry.Kind, entry.To) == (ActivityKind.SubtaskAdded, "Print the posters"));
            Assert.Contains(history, entry => (entry.Kind, entry.From) == (ActivityKind.SubtaskDeleted, "Print the posters"));
        }
    }

    [Fact]
    public async Task What_a_persons_agents_did_names_no_subtask_they_can_no_longer_read()
    {
        await _mona.AssignTeamAsync(_parent, _engineering);
        await using (McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_omar.Browser)).AccessToken))
            await agent.CallOkAsync("create_subtasks", new { subtasks = new { parentId = _parent, names = new[] { "Fold the flyers" } } });

        ITaskActivityService activity = _workspace.Server.Api<ITaskActivityService>(_omar.Browser);
        Assert.Contains((await activity.GetByAgentsAsync(new AgentActivityQuery(), Ct)).Items, action => action.Change?.To == "Fold the flyers");

        await _omar.AssignTeamAsync(_parent, _art);

        Assert.Empty((await activity.GetByAgentsAsync(new AgentActivityQuery(), Ct)).Items);
    }

    private Task<long> AddSubtaskAsync(string name) => _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _parent, Name = name }, Ct);

    /// <summary>Moves, sections, deletes and restores a subtask.</summary>
    private async Task ChangeAsync(long subtask)
    {
        long section = await _mona.SubtaskSections.AddSectionAsync(new NewSubtaskSectionForm { TaskId = _parent, Name = "Ink" }, Ct);
        long neighbour = subtask == _followed ? _sibling : _followed;
        await _mona.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = subtask, NeighbourId = neighbour, IsAfterNeighbour = subtask == _followed }, Ct);
        await _mona.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = subtask, SectionId = section }, Ct);
        await _mona.Tasks.MoveSubtaskAsync(new MoveSubtaskForm { SubtaskId = subtask }, Ct);
        await Deletion(_mona).DeleteTaskAsync(subtask, Ct);
        await Deletion(_workspace.Admin).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = subtask }, Ct);
    }

    /// <summary>The history of the parent as a member reads it, oldest first.</summary>
    private async Task<IReadOnlyList<ActivityView>> HistoryAsync(TestWorkspace.Member member) =>
        (await _workspace.Server.Api<ITaskActivityService>(member.Browser).GetActivityAsync(_parent, Ct)).Reverse().ToList();

    private IDeletionService Deletion(TestWorkspace.Member member) => _workspace.Server.Api<IDeletionService>(member.Browser);
}
