using Hasana.Application.Activity;
using Hasana.Application.Goals;
using Hasana.Application.Inbox;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Teams;
using Hasana.Domain.Comments;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>Who is told when a save replaces words somebody else saved in a description, and what the notice shows them.</summary>
public sealed class ReplacedDescriptionTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly GoalPeriod PERIOD = GoalPeriod.Between(new DateOnly(2027, 1, 1), new DateOnly(2027, 3, 31));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _huda = null!;
    private long _art;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.AgentTools);
        _art = await _workspace.CreateTeamAsync("Art");
        _sara = await _workspace.AddPersonToAsync("Sara Khan", (_art, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Haddad", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Nasser", (_art, TeamRole.Member));
        _project = await _sara.CreateProjectAsync("Spring release", _art);
        _task = await _sara.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task The_writer_whose_words_a_later_save_replaced_is_told_by_whom_and_sees_them()
    {
        int read = await EditorOf(_sara).SaveAsync("The text", null);
        await EditorOf(_omar).SaveAsync("The text and a phone number", read);

        await EditorOf(_sara).SaveAsync("The text and an address", read);

        InboxItemView told = Assert.Single(await ToldAsync(_omar));
        Assert.Equal((NoticeKind.DescriptionReplaced, _task, _sara.Id, "Sara Khan replaced words you saved in the description of Sketch the hero"), (told.Kind, told.TaskId, told.Actor.Id, Plain(told.Text)));
        ReplacedText replaced = await Inbox(_omar).GetReplacedTextAsync(told.Id, Ct);
        Assert.Contains("phone number", TextOf(replaced.Changes, DiffKind.Removed), StringComparison.Ordinal);
        Assert.Contains("address", TextOf(replaced.Changes, DiffKind.Added), StringComparison.Ordinal);
        Assert.Empty(await ToldAsync(_sara));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownInboxItem, () => Inbox(_sara).GetReplacedTextAsync(told.Id, Ct));
    }

    [Fact]
    public async Task Nobody_is_told_by_a_writer_who_had_read_the_words_or_whose_text_keeps_them()
    {
        int read = await EditorOf(_sara).SaveAsync("The text", null);
        int omars = await EditorOf(_omar).SaveAsync("The text and a phone number", read);
        await EditorOf(_sara).SaveAsync("The text and a phone number and an address", read);

        await EditorOf(_huda).SaveAsync("All new", omars + 1);

        Assert.Empty(await ToldAsync(_omar));
        Assert.Empty(await ToldAsync(_sara));
    }

    [Fact]
    public async Task A_writer_whose_words_somebody_else_had_already_replaced_is_not_told()
    {
        int read = await EditorOf(_sara).SaveAsync("Call", null);
        int omars = await EditorOf(_omar).SaveAsync("Call the phone", read);
        await EditorOf(_huda).SaveAsync("Call a door", omars);

        await EditorOf(_sara).SaveAsync("Call me", read);

        Assert.Empty(await ToldAsync(_omar));
        Assert.Single(await ToldAsync(_huda));
    }

    [Fact]
    public async Task Everybody_whose_words_were_lost_is_told_once_for_each_editor()
    {
        int read = await EditorOf(_sara).SaveAsync("The text", null);
        int omars = await EditorOf(_omar).SaveAsync("The text, phone 1", read);
        await EditorOf(_huda).SaveAsync("The text, phone 1, door 2", omars);

        Editor first = EditorOf(_sara);
        int saras = await first.SaveAsync("The text by Sara", read);
        Assert.Equal((1, 1), ((await ToldAsync(_omar)).Count, (await ToldAsync(_huda)).Count));

        await EditorOf(_omar).SaveAsync("The text by Sara, phone 3", saras);
        await first.SaveAsync("The text by Sara alone", saras);
        Assert.Single(await ToldAsync(_omar));

        int now = (await _sara.Tasks.GetTaskAsync(_task, Ct)).DescriptionVersion;
        await EditorOf(_omar).SaveAsync("The text by Sara alone, phone 4", now);
        await EditorOf(_sara).SaveAsync("The text by Sara again", now);
        Assert.Equal((2, 1), ((await ToldAsync(_omar)).Count, (await ToldAsync(_huda)).Count));
    }

    [Fact]
    public async Task Replacing_ones_own_words_from_another_tab_tells_nobody()
    {
        int read = await EditorOf(_omar).SaveAsync("The text", null);
        await EditorOf(_omar).SaveAsync("The text in one tab", read);

        await EditorOf(_omar).SaveAsync("The text in another", read);

        Assert.Empty(await ToldAsync(_omar));
    }

    [Fact]
    public async Task A_writer_who_took_their_words_back_themselves_is_not_told()
    {
        int read = await EditorOf(_sara).SaveAsync("The text", null);
        Editor omars = EditorOf(_omar);
        int written = await omars.SaveAsync("The text and more", read);
        await omars.SaveAsync("The text", written);

        await EditorOf(_sara).SaveAsync("The text and an address", read);

        Assert.Empty(await ToldAsync(_omar));
    }

    [Fact]
    public async Task The_notice_goes_once_the_writer_brings_the_words_back()
    {
        int read = await EditorOf(_sara).SaveAsync("The text", null);
        await EditorOf(_omar).SaveAsync("The text and a phone number", read);
        Editor saras = EditorOf(_sara);
        int replacing = await saras.SaveAsync("The text and an address", read);
        Assert.Single(await ToldAsync(_omar));

        await saras.SaveAsync("The text and a phone number", replacing);

        Assert.Empty(await ToldAsync(_omar));
    }

    [Fact]
    public async Task An_Agent_that_replaces_a_text_tells_whoever_saved_it_last_however_old_it_is()
    {
        await EditorOf(_omar).SaveAsync("The text by Omar", null);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_sara.Browser)).AccessToken);

        await agent.CallOkAsync("update_task", new { update = new { taskId = _task, description = "The text by Omar\n\nand more" } });
        await agent.CallOkAsync("update_task", new { update = new { taskId = _task, description = "The long text\n\nby Omar\n\nand more" } });
        Assert.Empty(await ToldAsync(_omar));

        await EditorOf(_huda).SaveAsync("The text by Huda", (await _sara.Tasks.GetTaskAsync(_task, Ct)).DescriptionVersion);
        await agent.CallOkAsync("update_task", new { update = new { taskId = _task, description = "Written anew" } });

        InboxItemView told = Assert.Single(await ToldAsync(_huda));
        Assert.Equal((ActorKind.Agent, _sara.Id), (told.Actor.Kind, told.Actor.Id));
        Assert.Empty(await ToldAsync(_omar));

        await agent.CallOkAsync("update_task", new { update = new { taskId = _task, description = "And anew" } });
        Assert.Single(await ToldAsync(_huda));
        Assert.Empty(await ToldAsync(_sara));
    }

    [Fact]
    public async Task An_Agent_that_only_puts_the_words_in_another_order_tells_whoever_saved_them()
    {
        await EditorOf(_omar).SaveAsync("Ali pays Omar", null);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_sara.Browser)).AccessToken);

        await agent.CallOkAsync("update_task", new { update = new { taskId = _task, description = "Omar pays Ali" } });

        Assert.Single(await ToldAsync(_omar));
    }

    [Fact]
    public async Task An_Agent_that_replaces_a_project_description_tells_whoever_saved_it_last()
    {
        await _workspace.Server.Api<IProjectOverviewService>(_omar.Browser).DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = _project, Description = "By Omar", StartedFrom = 0 }, Ct);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_sara.Browser)).AccessToken);

        await agent.CallOkAsync("update_project", new { update = new { projectId = _project, description = "Written anew" } });

        InboxItemView told = Assert.Single(await ToldAsync(_omar));
        Assert.Equal((NoticeKind.ProjectDescriptionReplaced, ActorKind.Agent, _sara.Id), (told.Kind, told.Actor.Kind, told.Actor.Id));
    }

    [Fact]
    public async Task An_Agent_that_mentions_whom_it_replaces_tells_them_of_both()
    {
        await EditorOf(_omar).SaveAsync("The text by Omar", null);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_sara.Browser)).AccessToken);

        await agent.CallOkAsync("update_task", new { update = new { taskId = _task, description = $"Ask [@x](hasana:person/{_omar.Id})" } });

        Assert.Single(await ToldAsync(_omar));
        Assert.Equal(1, await _workspace.ToldAsync(_omar, NoticeKind.MentionedYou));
    }

    [Fact]
    public async Task Only_somebody_who_may_still_read_the_project_is_told_and_keeps_the_link()
    {
        long secret = await _sara.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        IProjectOverviewService saras = _workspace.Server.Api<IProjectOverviewService>(_sara.Browser);
        IProjectOverviewService omars = _workspace.Server.Api<IProjectOverviewService>(_omar.Browser);
        await omars.DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = secret, Description = "By Omar", StartedFrom = 0 }, Ct);
        await saras.DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = secret, Description = "By Sara", StartedFrom = 0 }, Ct);
        InboxItemView told = Assert.Single(await ToldAsync(_omar));

        await _workspace.Admin.Teams.RemoveMemberAsync(_art, _omar.Id, Ct);

        Assert.Empty(await ToldAsync(_omar));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownInboxItem, () => Inbox(_omar).GetReplacedTextAsync(told.Id, Ct));
    }

    [Fact]
    public async Task Somebody_who_lost_the_right_to_read_before_their_words_were_replaced_is_never_told()
    {
        long secret = await _sara.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        await _workspace.Server.Api<IProjectOverviewService>(_omar.Browser).DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = secret, Description = "By Omar", StartedFrom = 0 }, Ct);
        await _workspace.Admin.Teams.RemoveMemberAsync(_art, _omar.Id, Ct);

        await _workspace.Server.Api<IProjectOverviewService>(_sara.Browser).DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = secret, Description = "By Sara", StartedFrom = 0 }, Ct);
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _art, PersonId = _omar.Id, Role = TeamRole.Member }, Ct);

        Assert.Empty(await ToldAsync(_omar));
    }

    [Theory]
    [InlineData(NoticeKind.ProjectDescriptionReplaced, "the project Spring release")]
    [InlineData(NoticeKind.GoalDescriptionReplaced, "the goal Grow")]
    [InlineData(NoticeKind.TemplateDescriptionReplaced, "the template Launch")]
    public async Task It_holds_for_the_descriptions_of_projects_goals_and_project_templates(NoticeKind kind, string named)
    {
        Func<TestWorkspace.Member, string, Task<SavedDescription>> save = await SaverOfAsync(kind);
        await save(_omar, "By Omar");

        await save(_sara, "By Sara");

        InboxItemView told = Assert.Single(await ToldAsync(_omar));
        Assert.Equal((kind, $"Sara Khan replaced words you saved in the description of {named}"), (told.Kind, Plain(told.Text)));
        Assert.Equal("Omar", TextOf((await Inbox(_omar).GetReplacedTextAsync(told.Id, Ct)).Changes, DiffKind.Removed));
        Assert.Empty(await ToldAsync(_sara));
    }

    [Fact]
    public async Task It_holds_for_the_tasks_of_a_Task_template_and_the_notice_goes_with_the_template()
    {
        ITaskTemplateService saras = _workspace.Server.Api<ITaskTemplateService>(_sara.Browser);
        long templateId = await saras.CreateTemplateAsync(new NewTaskTemplateForm { ProjectId = _project, Name = "Onboard" }, Ct);
        long taskId = (await saras.GetTemplateAsync(templateId, Ct)).Tasks[0].Id;
        await _workspace.Server.Api<ITaskTemplateService>(_omar.Browser).DescribeTaskAsync(FormOf("By Omar"), Ct);

        await saras.DescribeTaskAsync(FormOf("By Sara"), Ct);

        InboxItemView told = Assert.Single(await ToldAsync(_omar));
        Assert.Equal((NoticeKind.TemplateDescriptionReplaced, templateId, _project, "Sara Khan replaced words you saved in the description of the template Onboard"), (told.Kind, told.TaskTemplateId, told.ProjectId, Plain(told.Text)));
        Assert.Equal("Omar", TextOf((await Inbox(_omar).GetReplacedTextAsync(told.Id, Ct)).Changes, DiffKind.Removed));

        await saras.DeleteTemplateAsync(templateId, Ct);
        Assert.Empty(await ToldAsync(_omar));

        TemplateTaskDescriptionForm FormOf(string text) => new() { TemplateId = templateId, TemplateTaskId = taskId, Description = text, StartedFrom = 0 };
    }

    private static string Plain(string text) => text.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal);

    private static string TextOf(DescriptionDiff diff, DiffKind kind) => string.Concat(diff.Lines.SelectMany(line => line.Parts).Where(part => part.Kind == kind).Select(part => part.Text));

    private IInboxService Inbox(TestWorkspace.Member member) => _workspace.Server.Api<IInboxService>(member.Browser);

    private async Task<IReadOnlyList<InboxItemView>> ToldAsync(TestWorkspace.Member member) =>
        (await Inbox(member).GetItemsAsync(InboxQueue.Activity, Ct)).Where(item => item.IsAboutReplacedText).ToList();

    /// <summary>An editor of the task's description that <paramref name="member" /> opens.</summary>
    private Editor EditorOf(TestWorkspace.Member member) => new(member, _task);

    /// <summary>What saves the description of an item a notice of <paramref name="kind" /> is about, started from an empty one.</summary>
    private async Task<Func<TestWorkspace.Member, string, Task<SavedDescription>>> SaverOfAsync(NoticeKind kind)
    {
        switch (kind)
        {
            case NoticeKind.ProjectDescriptionReplaced:
                return (member, text) => _workspace.Server.Api<IProjectOverviewService>(member.Browser).DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = _project, Description = text, StartedFrom = 0 }, Ct);
            case NoticeKind.GoalDescriptionReplaced:
                long goalId = await _workspace.Server.Api<IGoalService>(_sara.Browser).CreateGoalAsync(new NewGoalForm { Name = "Grow", TeamId = _art, Period = PERIOD }, Ct);
                return (member, text) => _workspace.Server.Api<IGoalService>(member.Browser).DescribeAsync(new GoalDescriptionForm { GoalId = goalId, Description = text, StartedFrom = 0 }, Ct);
            default:
                long templateId = await _workspace.Server.Api<IProjectTemplateService>(_sara.Browser).CreateTemplateAsync(new NewProjectTemplateForm { Name = "Launch", TeamId = _art, Kind = ProjectKind.Delivery }, Ct);
                return (member, text) => _workspace.Server.Api<IProjectTemplateService>(member.Browser).DescribeTemplateAsync(new ProjectTemplateDescriptionForm { TemplateId = templateId, Description = text, StartedFrom = 0 }, Ct);
        }
    }

    /// <summary>An editor of a task's description that numbers its saves.</summary>
    private sealed class Editor(TestWorkspace.Member writer, long taskId)
    {
        private readonly Guid _id = Guid.NewGuid();
        private int _count;

        /// <summary>Saves <paramref name="text" />, written on from <paramref name="startedFrom" />; which writing it is.</summary>
        public async Task<int> SaveAsync(string text, int? startedFrom)
        {
            SaveTurn turn = new() { EditorId = _id, Number = ++_count };
            return (await writer.Tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = taskId, Description = text, StartedFrom = startedFrom, Turn = turn }, Ct)).Version;
        }
    }
}
