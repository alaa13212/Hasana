using Hasana.Application.Agents;
using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Agents;
using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>The condition that finds tasks by the Forms that made them or were filled in on them.</summary>
public sealed class FormConditionTests(PostgresContainer postgres) : FormTestsBase(postgres)
{
    private static readonly DateOnly TODAY = new(2026, 12, 14);

    [Fact]
    public async Task A_task_matches_each_form_it_came_through_and_a_task_nobody_sent_matches_none()
    {
        long banner = await Forms.OfferAsync("Banner request");
        long print = await Forms.OfferAsync("Print request");
        long made = await Forms.SendAsync((Cast.Omar, banner, "Mural"));
        long byPrint = await Forms.SendAsync((Cast.Omar, print, "Leaflet"));
        long typed = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Forms.FillInAsync((Cast.Mona, print, made));

        Assert.Equal([made], await FindAsync(FilterOperator.Is, banner));
        Assert.Equal([made, byPrint], await FindAsync(FilterOperator.Is, print));
        Assert.Equal([made, byPrint], await FindAsync(FilterOperator.Is, banner, print));
        Assert.Equal([byPrint, typed], await FindAsync(FilterOperator.IsNot, banner));
        Assert.Equal([typed], await FindAsync(FilterOperator.IsNot, banner, print));
        Assert.Equal([typed], await FindAsync(Cast.Mona, FormCast.WhereNone(FilterOperator.Is)));
        Assert.Equal([made, byPrint], await FindAsync(Cast.Mona, FormCast.WhereNone(FilterOperator.IsNot)));
    }

    [Fact]
    public async Task The_next_copy_of_a_Repeat_matches_no_form()
    {
        long form = await Forms.OfferAsync("Banner request");
        long made = await Forms.SendAsync((Cast.Omar, form, "Mural"));
        await Cast.Sami.AcceptAsync(made, Cast.Mona.Id);
        await Cast.Sami.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(made, TODAY.AddDays(1)), Ct);
        await Cast.Sami.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = made, Kind = RepeatKind.WorkingDays }, Ct);
        await Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = made, Status = WorkStatus.Done }, Ct);

        Assert.Equal([made], await FindAsync(Cast.Mona, FormCast.WhereNone(FilterOperator.IsNot)));
        Assert.Single(await FindAsync(Cast.Mona, FormCast.WhereNone(FilterOperator.Is)));
    }

    [Fact]
    public async Task The_picker_lists_the_forms_a_person_finds_and_closed_ones_only_to_readers_of_their_project()
    {
        long hidden = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        long offered = await Forms.OfferAsync("Offered request", hidden);
        long closed = await Forms.OfferAsync("Closed request", hidden);
        await Forms.SetAudienceAsync(closed, FormAudience.Nobody);
        long inside = await Forms.OpenAsync(content => content.Name = "Inside request", hidden);

        Assert.Equal([closed, inside, offered], await OfferedToAsync(Cast.Mona));
        Assert.Equal([offered], await OfferedToAsync(Cast.Omar));
        Assert.Equal([offered], (await Search(Cast.Omar).SuggestAsync(new SearchSuggestForm { Operator = SearchOperator.Form, Text = "request" }, Ct)).Select(suggestion => suggestion.Id));
    }

    [Fact]
    public async Task A_form_the_reader_may_not_see_reveals_nothing_and_narrows_nothing()
    {
        long hidden = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        long secret = await Forms.OpenAsync(content => content.Name = "Secret request", hidden);
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        FilterGroup named = FormCast.Where(FilterOperator.Is, secret);

        Assert.True((await Filters(Cast.Omar).MarkUnavailableAsync(named, null, Ct))!.Conditions.Single().IsUnavailable);
        Assert.False((await Filters(Cast.Mona).MarkUnavailableAsync(named, null, Ct))!.Conditions.Single().IsUnavailable);
        Assert.Null((await Search(Cast.Omar).NameAsync(new SearchNameForm { Where = named }, Ct)).NameOf(FilterValueType.Form, secret));
        Assert.Equal("Secret request", (await Search(Cast.Mona).NameAsync(new SearchNameForm { Where = named }, Ct)).NameOf(FilterValueType.Form, secret));
        Assert.Equal([task], await FindAsync(Cast.Omar, named));
        Assert.Empty(await FindAsync(Cast.Mona, named));
    }

    [Fact]
    public async Task A_saved_view_naming_a_form_that_was_deleted_says_so_and_shows_every_task()
    {
        long campaign = await Cast.Mona.CreateProjectAsync("Campaign", Cast.ArtId);
        long form = await Forms.OfferAsync("Banner request", campaign);
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Forms.FillInAsync((Cast.Mona, form, task));
        long other = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Ink");
        SavedViewTarget page = new() { Page = SavedViewPage.Project, ProjectId = Cast.ProjectId };
        ISavedViewService views = Cast.Workspace.Server.Api<ISavedViewService>(Cast.Mona.Browser);
        long view = await views.CreateViewAsync(new NewViewForm { Target = page, Name = "Banners", Settings = new SavedViewSettings { Where = FormCast.Where(FilterOperator.Is, form) } }, Ct);

        FilterGroup before = await WhereAsync();
        Assert.False(before.Conditions[0].IsUnavailable);
        Assert.Equal([task], await ShownAsync(before));

        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Sami.Browser).DeleteProjectAsync(campaign, Ct);

        FilterGroup after = await WhereAsync();
        Assert.True(after.Conditions[0].IsUnavailable);
        Assert.Equal([task, other], await ShownAsync(after));

        async Task<FilterGroup> WhereAsync() => (await views.GetViewAsync(new ViewReference { Target = page, ViewId = view }, Ct)).View!.Settings.Where!;

        async Task<IEnumerable<long>> ShownAsync(FilterGroup where) =>
            (await Cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = Cast.ProjectId, Where = where }, Ct)).Sections.SelectMany(section => section.Tasks).Select(row => row.Id).Order();
    }

    [Fact]
    public async Task An_agents_search_and_list_take_the_operator_and_the_filter_of_a_link()
    {
        long form = await Forms.OfferAsync("Banner request");
        long made = await Forms.SendAsync((Cast.Omar, form, "Mural"));
        await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await using McpClient agent = await Cast.Workspace.Server.Agents.OpenMcpAsync((await Cast.Workspace.Server.Agents.ConnectAsync(Cast.Mona.Browser, AgentAccess.ReadOnly)).AccessToken);

        foreach (string query in new[] { $"form:{form}", $"mural FORM:{form}", $"filter={Uri.EscapeDataString(FilterAddress.Write(FormCast.Where(FilterOperator.Is, form))!)}" })
        {
            Assert.Equal([made], (await agent.ReadAsync<AgentSearchResults>("search", new { search = new { query } })).Tasks.Items.Select(task => task.Id));
            Assert.Equal([made], (await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { query } })).Items.Select(task => task.Id));
        }
    }

    [Fact]
    public async Task An_agents_search_refuses_a_typed_form_that_is_missing_deleted_or_hidden_from_its_person()
    {
        long hidden = await Forms.OpenAsync(projectId: await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private)));
        long campaign = await Cast.Mona.CreateProjectAsync("Campaign", Cast.ArtId);
        long deleted = await Forms.OpenAsync(projectId: campaign);
        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Sami.Browser).DeleteProjectAsync(campaign, Ct);
        long known = await Forms.OfferAsync("Banner request");
        await using McpClient agent = await Cast.Workspace.Server.Agents.OpenMcpAsync((await Cast.Workspace.Server.Agents.ConnectAsync(Cast.Omar.Browser, AgentAccess.ReadOnly)).AccessToken);

        foreach (long form in new[] { hidden, deleted, TestWorkspace.UNKNOWN_ID })
        {
            foreach (string query in new[] { $"form:{form}", $"?q=form:{form}", $"form:{known} form:{form}" })
            {
                await agent.AssertRefusedAsync(Refusal.UnknownForm, ("search", McpClientCalls.Args(new { search = new { query } })));
                await agent.AssertRefusedAsync(Refusal.UnknownForm, ("list_tasks", McpClientCalls.Args(new { list = new { query } })));
                await agent.AssertRefusedAsync(Refusal.UnknownForm, ("list_my_tasks", McpClientCalls.Args(new { mine = new { query } })));
            }
        }
    }

    private protected override Task<ArtTeamCast> StartCastAsync() => ArtTeamCast.StartAsync(Postgres, TODAY);

    private ISearchService Search(TestWorkspace.Member member) => Cast.Workspace.Server.Api<ISearchService>(member.Browser);

    private ITaskFilterService Filters(TestWorkspace.Member member) => Cast.Workspace.Server.Api<ITaskFilterService>(member.Browser);

    private async Task<IEnumerable<long>> OfferedToAsync(TestWorkspace.Member member) => (await Filters(member).GetChoicesAsync(null, Ct)).Forms.Select(form => form.Id);

    /// <summary>The ids of the tasks Mona finds, in the order they were made.</summary>
    private Task<IReadOnlyList<long>> FindAsync(FilterOperator filterOperator, params long[] forms) => FindAsync(Cast.Mona, FormCast.Where(filterOperator, forms));

    private async Task<IReadOnlyList<long>> FindAsync(TestWorkspace.Member member, FilterGroup where) =>
        (await Search(member).SearchAsync(new SearchForm { Where = where }, Ct)).Tasks.Items.Select(task => task.Id).Order().ToList();
}
