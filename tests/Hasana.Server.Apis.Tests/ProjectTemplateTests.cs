using Hasana.Application.Attachments;
using Hasana.Application.Changes;
using Hasana.Application.Filtering;
using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>Project templates of Art, whose projects Mona, Sami, Dina and Lina work on; Huda works on Air's, and Omar on none.</summary>
public sealed class ProjectTemplateTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly MONDAY = new(2026, 12, 14);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _rami = null!;
    private long _air;

    private TestWorkspace Workspace => _cast.Workspace;

    private TestWorkspace.Member Mona => _cast.Mona;

    private TestWorkspace.Member Sami => _cast.Sami;

    private TestWorkspace.Member Omar => _cast.Omar;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres, MONDAY);
        _air = await Workspace.CreateTeamAsync("Air");
        _huda = await Workspace.AddPersonToAsync("Huda Karim", (_air, TeamRole.Member));
        _rami = await Workspace.AddPersonToAsync("Rami Saleh", (_air, TeamRole.Lead));
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task Whoever_works_on_the_teams_projects_makes_changes_and_deletes_a_template_and_a_reader_does_not()
    {
        long id = await Templates(Mona).CreateTemplateAsync(New("Launch"), Ct);

        ProjectTemplateForm form = await FormAsync(Sami, id);
        form.Name = "  Big launch ";
        form.Sections = [new TemplateSectionAnswer(null, "Plan"), new TemplateSectionAnswer(null, " Ship ")];
        await Templates(Sami).ChangeTemplateAsync(form, Ct);

        ProjectTemplateDetail seen = await Templates(Omar).GetTemplateAsync(id, Ct);
        Assert.Equal(("Big launch", ProjectKind.Delivery, ItemVisibility.Public, "Art", false), (seen.Name, seen.Kind, seen.Visibility, seen.TeamName, seen.CanChange));
        Assert.Equal(["Plan", "Ship"], seen.Sections.Select(section => section.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectTemplateChangeNotAllowed, () => Templates(Omar).ChangeTemplateAsync(ProjectTemplateForm.From(seen), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectTemplateChangeNotAllowed, () => Templates(Omar).DeleteTemplateAsync(id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectTemplateChangeNotAllowed, () => Templates(_huda).CreateTemplateAsync(New("Mine"), Ct));
        NewProjectTemplateForm teamless = New("Mine");
        teamless.TeamId = 0;
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Templates(Mona).CreateTemplateAsync(teamless, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingProjectTemplateName, () => Templates(Mona).CreateTemplateAsync(New(" "), Ct));

        await Templates(Mona).DeleteTemplateAsync(id, Ct);

        Assert.Empty(await Templates(Mona).GetTemplatesAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProjectTemplate, () => Templates(Mona).GetTemplateAsync(id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProjectTemplate, () => Templates(Mona).ChangeTemplateAsync(form, Ct));
    }

    [Fact]
    public async Task A_template_holds_no_more_fields_and_options_than_a_project_may_and_one_that_has_more_can_be_edited_but_not_grow()
    {
        long id = await Templates(Mona).CreateTemplateAsync(New("Launch"), Ct);
        ProjectTemplateForm form = await FormAsync(Mona, id);
        form.Fields = [.. Fields(100), Text("One more")];
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyTemplateFields, () => Templates(Mona).ChangeTemplateAsync(form, Ct));
        form.Fields = [Dropdown(501)];
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyFieldOptions, () => Templates(Mona).ChangeTemplateAsync(form, Ct));
        form.Fields = [.. Fields(99), Dropdown(500)];
        await Templates(Mona).ChangeTemplateAsync(form, Ct);
        await using (HasanaDbContext db = Workspace.OpenDatabase())
        {
            db.ProjectTemplateFields.Add(new ProjectTemplateField { ProjectTemplateId = id, Name = "Older", Position = 101 });
            await db.SaveChangesAsync(Ct);
        }

        form = await FormAsync(Mona, id);
        form.Name = "Big launch";
        await Templates(Mona).ChangeTemplateAsync(form, Ct);

        form = await FormAsync(Mona, id);
        Assert.Equal(("Big launch", 101), (form.Name, form.Fields.Count));
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyCustomFields, () => Templates(Mona).CreateProjectAsync(Using(id, (Mona, _cast.ArtId)), Ct));
        form.Fields = [.. form.Fields, Text("One more")];
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyTemplateFields, () => Templates(Mona).ChangeTemplateAsync(form, Ct));

        static TemplateFieldForm Text(string name) => new() { Name = name, Kind = CustomFieldKind.Text };

        static IEnumerable<TemplateFieldForm> Fields(int count) => Enumerable.Range(1, count).Select(number => Text($"Field {number}"));

        static TemplateFieldForm Dropdown(int count) => new() { Name = "Size", Kind = CustomFieldKind.Dropdown, OptionNames = Enumerable.Range(1, count).Select(number => $"Option {number}").ToList() };
    }

    [Fact]
    public async Task A_project_with_more_listed_fields_than_a_template_may_have_is_not_saved_as_one()
    {
        await ImportAsync(Enumerable.Range(1, 101).Select(number => new CustomField { Name = $"Field {number}", Position = number, IsOffList = number == 101 }));
        await SaveAsync(_cast.ProjectId, (Mona, _cast.ArtId));
        await ImportAsync([new CustomField { Name = "One more", Position = 102 }]);

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyTemplateFields, () => SaveAsync(_cast.ProjectId, (Mona, _cast.ArtId)));

        Assert.Single(await Templates(Mona).GetTemplatesAsync(Ct));
    }

    [Fact]
    public async Task An_imported_Dropdown_past_the_limit_keeps_all_its_options_in_a_template_and_in_the_project_made_from_it()
    {
        string[] names = Enumerable.Range(1, 501).Select(number => $"Option {number}").ToArray();
        await ImportAsync([new CustomField { Name = "Size", Kind = CustomFieldKind.Dropdown, Position = 1, Options = names.Select((name, index) => new CustomFieldOption { Name = name, Position = index + 1 }).ToList() }]);

        long template = await SaveAsync(_cast.ProjectId, (Mona, _cast.ArtId));
        Assert.Equal(names, Assert.Single((await FormAsync(Mona, template)).Fields).OptionNames);

        long made = (await Templates(Mona).CreateProjectAsync(Using(template, (Mona, _cast.ArtId)), Ct)).ProjectId;
        Assert.Equal(names, Assert.Single(await Mona.Fields.GetProjectFieldsAsync(made, Ct)).Options.Select(option => option.Name));
    }

    [Fact]
    public async Task A_Private_template_exists_only_for_whoever_works_on_its_teams_projects()
    {
        NewProjectTemplateForm hidden = New("Hidden");
        hidden.Visibility = ItemVisibility.Private;
        long id = await Templates(Mona).CreateTemplateAsync(hidden, Ct);
        ProjectTemplateForm form = await FormAsync(Mona, id);

        Assert.Equal(["Hidden"], (await Templates(_cast.Lina).GetTemplatesAsync(Ct)).Select(template => template.Name));
        foreach (TestWorkspace.Member outsider in new[] { Omar, _huda, Workspace.Admin })
        {
            Assert.Empty(await Templates(outsider).GetTemplatesAsync(Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProjectTemplate, () => Templates(outsider).GetTemplateAsync(id, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProjectTemplate, () => Templates(outsider).ChangeTemplateAsync(form, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProjectTemplate, () => Templates(outsider).DeleteTemplateAsync(id, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProjectTemplate, () => Templates(outsider).CreateProjectAsync(Using(id, (outsider, _air)), Ct));
        }
    }

    [Fact]
    public async Task A_project_saved_as_a_template_and_used_gives_a_project_of_the_same_setup_without_its_tasks_dates_or_Key_resources()
    {
        long portfolio = await PortfolioAsync(_cast.Lina, ("Launches", _cast.ArtId, ItemVisibility.Public));
        long source = await SetUpProjectAsync();
        await Portfolios(Mona).ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = portfolio, AddedProjectIds = [source] }, Ct);
        AttachmentPlace resources = new() { ProjectId = source };
        await new AttachmentCalls(Workspace, Mona).UploadAsync(resources, "brief.pdf");
        await new AttachmentCalls(Workspace, Mona).Service.AddLinkAsync(new NewLinkForm { Place = resources, Url = "https://figma.com/board", Name = "Board" }, Ct);
        Assert.Equal(2, (await Overviews(Mona).GetOverviewAsync(source, Ct)).KeyResources.Count);

        long template = await SaveAsync(source, (Mona, _cast.ArtId));
        ProjectFromTemplate made = await Templates(Mona).CreateProjectAsync(Using(template, (Mona, _cast.ArtId)), Ct);

        Assert.True(made.IsWhole);
        ProjectDetail project = await Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = made.ProjectId }, Ct);
        Assert.Equal(["Design", "Build"], project.Sections.Where(section => section.Id is not null).Select(section => section.Name));
        Assert.All(project.Sections, section => Assert.Empty(section.Tasks));
        Assert.Equal((ProjectKind.Delivery, null, null), (project.Kind, project.Dates.Start, project.Dates.TargetFinish));
        ProjectOverview overview = await Overviews(Mona).GetOverviewAsync(made.ProjectId, Ct);
        Assert.Equal(("What it is for.", Mona.Id), (overview.Description, overview.Owner!.Id));
        Assert.Equal(["Launches"], overview.Portfolios.Select(item => item.Name));
        Assert.Empty(overview.KeyResources);
        ProjectSettings settings = await Mona.Projects.GetProjectSettingsAsync(made.ProjectId, Ct);
        Assert.Equal((ItemVisibility.Private, ShiftMode.MaintainBuffer), (settings.Visibility, settings.ShiftMode));
        Assert.Equal(StatusCadence.Monthly, (await Statuses(Mona).GetCadenceAsync(made.ProjectId, Ct)).Cadence);
        Assert.Equal([_huda.Id], (await Mona.Projects.GetMembersAsync(made.ProjectId, Ct)).Select(member => member.PersonId));
        Assert.Equal(["Urgent"], (await Mona.Tags.GetProjectTagsAsync(made.ProjectId, Ct)).Select(tag => tag.Name));
        CustomFieldSummary field = Assert.Single(await Mona.Fields.GetProjectFieldsAsync(made.ProjectId, Ct));
        Assert.Equal(("Risk", CustomFieldKind.Dropdown), (field.Name, field.Kind));
        Assert.Equal(["Low", "High"], field.Options.Select(option => option.Name));
        Assert.Equal(ProjectActivityKind.Made, Assert.Single(await Overviews(Mona).GetActivityAsync(made.ProjectId, Ct)).Kind);
    }

    [Fact]
    public async Task Views_come_along_with_their_default_and_without_a_fixed_date_and_filter_by_the_new_projects_own_sections()
    {
        long source = await SetUpProjectAsync();
        SavedViewSettings settings = new() { Layout = ViewLayout.Board, Sort = TaskSort.DueDate, IsSortDescending = true, IsDoneGrouped = true, CompletionFilter = TaskFilter.All, Since = MONDAY, Where = await InBuildAsync(source) };
        await Views(Mona).CreateViewAsync(new NewViewForm { Target = PageOf(source), Name = "Building", Settings = settings }, Ct);
        await Views(Mona).SaveDefaultAsync(new SaveDefaultForm { Target = PageOf(source), Settings = new SavedViewSettings { Layout = ViewLayout.Overview } }, Ct);
        long template = await SaveAsync(source, (Mona, _cast.ArtId));

        ProjectTemplateDetail held = await Templates(Mona).GetTemplateAsync(template, Ct);
        long made = (await Templates(Mona).CreateProjectAsync(Using(template, (Mona, _cast.ArtId)), Ct)).ProjectId;

        PageViews views = await Views(Mona).GetViewsAsync(PageOf(made), Ct);
        Assert.Equal([(SavedView.DEFAULT_NAME, true), ("Building", false)], views.Views.Select(view => (view.Name, view.IsDefault)));
        Assert.Equal(ViewLayout.Overview, (await Views(Mona).GetDefaultAsync(PageOf(made), Ct)).View!.Settings.Layout);
        SavedViewSettings copied = await SettingsOfAsync(made, views.Views[1].Id);
        settings.Where = await InBuildAsync(made);
        settings.Since = null;
        Assert.Null(held.Views[1].Settings.Since);
        Assert.True(copied.IsSameAs(settings));
        Assert.False(copied.Where!.Conditions[0].IsUnavailable);
        FilterCondition inTemplate = held.Views[1].Settings.Where!.Conditions[0];
        Assert.False(inTemplate.IsUnavailable);
        Assert.Equal([held.Sections[1].Id!.Value], inTemplate.NamedIds());
    }

    [Fact]
    public async Task A_view_shows_the_fields_of_the_project_or_template_it_is_carried_to_without_those_taken_out()
    {
        long source = await SetUpProjectAsync();
        long notes = await Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = source, Name = "Notes", Kind = CustomFieldKind.Text }, Ct);
        long risk = (await Mona.Fields.GetProjectFieldsAsync(source, Ct)).Single(field => field.Name == "Risk").Id;
        await Views(Mona).CreateViewAsync(new NewViewForm { Target = PageOf(source), Name = "Fields", Settings = new SavedViewSettings { HasTagsHidden = true, FieldIds = [risk, notes] } }, Ct);
        long template = await SaveAsync(source, (Mona, _cast.ArtId));

        ProjectTemplateDetail held = await Templates(Mona).GetTemplateAsync(template, Ct);
        Assert.Equal(held.Fields.Select(field => field.Id!.Value).Order(), held.Views[0].Settings.FieldIds);
        ProjectTemplateForm form = await FormAsync(Mona, template);
        form.Fields = form.Fields.Where(field => field.Name == "Risk").ToList();
        await Templates(Mona).ChangeTemplateAsync(form, Ct);
        Assert.Single((await Templates(Mona).GetTemplateAsync(template, Ct)).Views[0].Settings.FieldIds);

        long made = (await Templates(Mona).CreateProjectAsync(Using(template, (Mona, _cast.ArtId)), Ct)).ProjectId;
        SavedViewSettings copied = await SettingsOfAsync(made, Assert.Single((await Views(Mona).GetViewsAsync(PageOf(made), Ct)).Views).Id);
        Assert.True(copied.HasTagsHidden);
        Assert.Equal((await Mona.Fields.GetProjectFieldsAsync(made, Ct)).Select(field => field.Id), copied.FieldIds);
    }

    [Fact]
    public async Task A_view_that_filters_by_a_section_taken_out_of_the_template_says_the_section_is_gone()
    {
        long source = await SetUpProjectAsync();
        await Views(Mona).CreateViewAsync(new NewViewForm { Target = PageOf(source), Name = "Building", Settings = new SavedViewSettings { Where = await InBuildAsync(source) } }, Ct);
        long template = await SaveAsync(source, (Mona, _cast.ArtId));

        ProjectTemplateForm form = await FormAsync(Mona, template);
        form.Sections = [form.Sections[0]];
        await Templates(Mona).ChangeTemplateAsync(form, Ct);

        Assert.True((await Templates(Mona).GetTemplateAsync(template, Ct)).Views[0].Settings.Where!.Conditions[0].IsUnavailable);
        long made = (await Templates(Mona).CreateProjectAsync(Using(template, (Mona, _cast.ArtId)), Ct)).ProjectId;
        long view = Assert.Single((await Views(Mona).GetViewsAsync(PageOf(made), Ct)).Views).Id;
        Assert.True((await SettingsOfAsync(made, view)).Where!.Conditions[0].IsUnavailable);
    }

    [Fact]
    public async Task A_template_view_that_filters_by_a_project_its_reader_may_not_read_says_the_project_is_gone()
    {
        long secret = await Mona.CreateProjectAsync("Secret", (_cast.ArtId, ItemVisibility.Private));
        long source = await SetUpProjectAsync();
        FilterGroup where = new() { Conditions = [new FilterCondition { Field = FilterField.Project, Operator = FilterOperator.Is, Values = [$"{secret}"] }] };
        await Views(Mona).CreateViewAsync(new NewViewForm { Target = PageOf(source), Name = "Secret work", Settings = new SavedViewSettings { Where = where } }, Ct);
        long template = await SaveAsync(source, (Mona, _cast.ArtId));

        Assert.False((await Templates(Mona).GetTemplateAsync(template, Ct)).Views[0].Settings.Where!.Conditions[0].IsUnavailable);
        Assert.True((await Templates(_huda).GetTemplateAsync(template, Ct)).Views[0].Settings.Where!.Conditions[0].IsUnavailable);
    }

    [Fact]
    public async Task Any_reader_of_a_project_saves_it_for_a_team_whose_projects_they_work_on()
    {
        long shared = await SaveAsync(_cast.ProjectId, (_huda, _air));
        long secret = await Mona.CreateProjectAsync("Secret", (_cast.ArtId, ItemVisibility.Private));

        Assert.Equal("Air", (await Templates(_huda).GetTemplateAsync(shared, Ct)).TeamName);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectTemplateChangeNotAllowed, () => SaveAsync(_cast.ProjectId, (_huda, _cast.ArtId)));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectTemplateChangeNotAllowed, () => SaveAsync(_cast.ProjectId, (Omar, _air)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => SaveAsync(secret, (_huda, _air)));
    }

    [Fact]
    public async Task Attached_files_stay_behind_and_mentions_come_along()
    {
        long file = await new AttachmentCalls(Workspace, Mona).UploadAsync(new AttachmentPlace { ProjectId = _cast.ProjectId }, "brief.pdf");
        await DescribeAsync(_cast.ProjectId, $"Ask [Omar](hasana:person/{Omar.Id}) about [brief](hasana:attachment/{file}) first.");

        long template = await SaveAsync(_cast.ProjectId, (Mona, _cast.ArtId));

        ProjectTemplateDetail seen = await Templates(Mona).GetTemplateAsync(template, Ct);
        Assert.Equal($"Ask [@Omar Haddad](hasana:person/{Omar.Id}) about  first.", seen.Description);
    }

    [Fact]
    public async Task What_the_template_names_and_the_new_project_cannot_have_is_left_out_and_named_or_only_counted()
    {
        long changeable = await PortfolioAsync(_cast.Lina, ("Launches", _cast.ArtId, ItemVisibility.Public));
        long readable = await PortfolioAsync(_rami, ("Air programme", _air, ItemVisibility.Public));
        long hidden = await PortfolioAsync(_rami, ("Zeppelin", _air, ItemVisibility.Private));
        TestWorkspace.Member gone = await Workspace.AddPersonAsync("Tala Rashid");
        await Mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = _cast.ProjectId, PersonId = gone.Id }, Ct);
        await Portfolios(Mona).ChangeItemsAsync(Listing(changeable), Ct);
        await Portfolios(_rami).ChangeItemsAsync(Listing(readable), Ct);
        await Portfolios(_rami).ChangeItemsAsync(Listing(hidden), Ct);
        long template = await SaveAsync(_cast.ProjectId, (Mona, _cast.ArtId));
        await DeactivateAsync(gone);

        ProjectTemplateDetail seen = await Templates(Mona).GetTemplateAsync(template, Ct);
        ProjectFromTemplate made = await Templates(Mona).CreateProjectAsync(Using(template, (Mona, _cast.ArtId)), Ct);

        Assert.Equal(["Air programme", "Launches"], seen.Portfolios.Select(portfolio => portfolio.Name));
        Assert.Equal(1, seen.PrivatePortfolioCount);
        Assert.Equal([("Tala Rashid", true)], seen.Members.Select(member => (member.Name, member.IsDeactivated)));
        Assert.False(made.IsWhole);
        Assert.Equal(["Tala Rashid"], made.LeftOutMembers);
        Assert.Equal(["Air programme"], made.LeftOutPortfolios);
        Assert.Equal(1, made.PrivatePortfolioCount);
        Assert.Empty(await Mona.Projects.GetMembersAsync(made.ProjectId, Ct));
        Assert.Equal(["Launches"], (await Overviews(_rami).GetOverviewAsync(made.ProjectId, Ct)).Portfolios.Select(item => item.Name));
    }

    [Fact]
    public async Task Saving_keeps_the_private_portfolios_and_the_deactivated_members_and_takes_no_new_ones()
    {
        long hidden = await PortfolioAsync(_rami, ("Zeppelin", _air, ItemVisibility.Private));
        long other = await PortfolioAsync(_rami, ("Airship", _air, ItemVisibility.Private));
        long open = await PortfolioAsync(_cast.Lina, ("Launches", _cast.ArtId, ItemVisibility.Public));
        TestWorkspace.Member gone = await Workspace.AddPersonAsync("Tala Rashid");
        TestWorkspace.Member alsoGone = await Workspace.AddPersonAsync("Adel Rashid");
        await Mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = _cast.ProjectId, PersonId = gone.Id }, Ct);
        await Portfolios(_rami).ChangeItemsAsync(Listing(hidden), Ct);
        long template = await SaveAsync(_cast.ProjectId, (Mona, _cast.ArtId));
        await DeactivateAsync(gone);
        await DeactivateAsync(alsoGone);

        ProjectTemplateForm form = await FormAsync(Mona, template);
        form.MemberIds = [gone.Id, Omar.Id];
        form.PortfolioIds = [open];
        await Templates(Mona).ChangeTemplateAsync(form, Ct);

        ProjectTemplateDetail seen = await Templates(Mona).GetTemplateAsync(template, Ct);
        Assert.Equal(["Omar Haddad", "Tala Rashid"], seen.Members.Select(member => member.Name));
        Assert.Equal(["Launches"], seen.Portfolios.Select(portfolio => portfolio.Name));
        Assert.Equal(1, seen.PrivatePortfolioCount);
        ProjectTemplateForm withPerson = ProjectTemplateForm.From(seen);
        withPerson.MemberIds = [.. withPerson.MemberIds, alsoGone.Id];
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => Templates(Mona).ChangeTemplateAsync(withPerson, Ct));
        foreach (long unreadable in new[] { hidden, other })
        {
            ProjectTemplateForm withPortfolio = ProjectTemplateForm.From(seen);
            withPortfolio.PortfolioIds = [open, unreadable];
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => Templates(Mona).ChangeTemplateAsync(withPortfolio, Ct));
        }
    }

    [Fact]
    public async Task A_template_made_from_nothing_holds_whatever_it_is_given()
    {
        long id = await BacklogTemplateAsync();
        ProjectTemplateForm form = await FormAsync(Mona, id);
        Assert.Equal((ShiftMode.None, ItemVisibility.Public, 0), (form.ShiftMode, form.ProjectVisibility, form.Sections.Count));

        form.Sections = [new TemplateSectionAnswer(null, "Soon")];
        form.Fields = [new TemplateFieldForm { Name = " Points ", Kind = CustomFieldKind.Number }, new TemplateFieldForm { Name = "Area", Kind = CustomFieldKind.Dropdown, OptionNames = ["Client", "Server"] }];
        form.Tags = [new TemplateTagAnswer(null, "Bug")];
        form.Views = [new TemplateViewForm { Name = "Board", IsDefault = true, Settings = new SavedViewSettings { Layout = ViewLayout.Board, Since = MONDAY } }];
        await Templates(Mona).ChangeTemplateAsync(form, Ct);
        ProjectTemplateForm again = await FormAsync(Mona, id);
        Assert.Null(again.Views[0].Settings.Since);
        again.Tags = [.. again.Tags, new TemplateTagAnswer(null, "Crash")];
        await Templates(Mona).ChangeTemplateAsync(again, Ct);
        long made = (await Templates(Mona).CreateProjectAsync(Using(id, (Mona, _cast.ArtId)), Ct)).ProjectId;

        Assert.Equal(["Points", "Area"], (await Mona.Fields.GetProjectFieldsAsync(made, Ct)).Select(field => field.Name));
        Assert.Equal(["Bug", "Crash"], (await Mona.Tags.GetProjectTagsAsync(made, Ct)).Select(tag => tag.Name));
        Assert.Equal(ProjectKind.Backlog, (await Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = made, IsHeaderOnly = true }, Ct)).Kind);
        Assert.Equal(ViewLayout.Board, (await Views(Mona).GetDefaultAsync(PageOf(made), Ct)).View!.Settings.Layout);
    }

    [Fact]
    public async Task What_a_template_cannot_hold_is_refused_and_changes_nothing()
    {
        long id = await Templates(Mona).CreateTemplateAsync(New("Launch"), Ct);
        (Refusal Expected, Action<ProjectTemplateForm> Spoil)[] cases =
        [
            (Refusal.MissingProjectTemplateName, form => form.Name = " "),
            (Refusal.MissingSectionName, form => form.Sections = [new TemplateSectionAnswer(null, " ")]),
            (Refusal.MissingFieldName, form => form.Fields = [new TemplateFieldForm()]),
            (Refusal.DuplicateFieldName, form => form.Fields = [new TemplateFieldForm { Name = "Points" }, new TemplateFieldForm { Name = "points " }]),
            (Refusal.InvalidFieldOptions, form => form.Fields = [new TemplateFieldForm { Name = "Risk", Kind = CustomFieldKind.Dropdown }]),
            (Refusal.DuplicateTagName, form => form.Tags = [new TemplateTagAnswer(null, "Bug"), new TemplateTagAnswer(null, "bug")]),
            (Refusal.ViewNameTaken, form => form.Views = [new TemplateViewForm { Name = "Mine" }, new TemplateViewForm { Name = "MINE" }]),
            (Refusal.InvalidViewName, form => form.Views = [new TemplateViewForm()]),
            (Refusal.InvalidSavedViewSettings, form => form.Views = [new TemplateViewForm { Name = "One", IsDefault = true }, new TemplateViewForm { Name = "Two", IsDefault = true }]),
            (Refusal.InvalidFilter, form => form.Views = [new TemplateViewForm { Name = "One", Settings = new SavedViewSettings { Where = new FilterGroup { Of = FilterOf.Projects } } }]),
        ];

        foreach ((Refusal expected, Action<ProjectTemplateForm> spoil) in cases)
        {
            ProjectTemplateForm form = await FormAsync(Mona, id);
            spoil(form);
            await TestWorkspace.AssertRefusedAsync(expected, () => Templates(Mona).ChangeTemplateAsync(form, Ct));
        }

        Assert.Equal(0, (await Templates(Mona).GetTemplateAsync(id, Ct)).Version);
    }

    [Fact]
    public async Task A_save_over_someone_elses_is_refused_until_it_names_their_version()
    {
        long id = await Templates(Mona).CreateTemplateAsync(New("Launch"), Ct);
        ProjectTemplateForm hers = await FormAsync(Mona, id);
        ProjectTemplateForm his = await FormAsync(Sami, id);
        his.Sections = [new TemplateSectionAnswer(null, "His")];
        await Templates(Sami).ChangeTemplateAsync(his, Ct);

        hers.Name = "Hers";
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectTemplateSavedMeanwhile, () => Templates(Mona).ChangeTemplateAsync(hers, Ct));
        hers.Version = (await Templates(Mona).GetTemplateAsync(id, Ct)).Version;
        await Templates(Mona).ChangeTemplateAsync(hers, Ct);

        ProjectTemplateDetail seen = await Templates(Mona).GetTemplateAsync(id, Ct);
        Assert.Equal("Hers", seen.Name);
        Assert.Empty(seen.Sections);
    }

    [Fact]
    public async Task A_save_over_someone_elses_goes_through_without_the_deactivated_member_they_took_out()
    {
        TestWorkspace.Member gone = await Workspace.AddPersonAsync("Tala Rashid");
        await Mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = _cast.ProjectId, PersonId = gone.Id }, Ct);
        await Mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = _cast.ProjectId, PersonId = Omar.Id }, Ct);
        long id = await SaveAsync(_cast.ProjectId, (Mona, _cast.ArtId));
        await DeactivateAsync(gone);
        ProjectTemplateForm hers = await FormAsync(Mona, id);
        ProjectTemplateForm his = await FormAsync(Sami, id);
        his.MemberIds = [];
        await Templates(Sami).ChangeTemplateAsync(his, Ct);

        hers.Version = (await Templates(Mona).GetTemplateAsync(id, Ct)).Version;
        await Templates(Mona).ChangeTemplateAsync(hers, Ct);

        Assert.Equal(["Omar Haddad"], (await Templates(Mona).GetTemplateAsync(id, Ct)).Members.Select(member => member.Name));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_save_goes_through_after_a_portfolio_of_the_template_turned_unreadable(bool isTakenOutMeanwhile)
    {
        long portfolio = await PortfolioAsync(_rami, ("Air programme", _air, ItemVisibility.Public));
        await Portfolios(_rami).ChangeItemsAsync(Listing(portfolio), Ct);
        long id = await SaveAsync(_cast.ProjectId, (Mona, _cast.ArtId));
        ProjectTemplateForm hers = await FormAsync(Mona, id);
        if (isTakenOutMeanwhile)
        {
            ProjectTemplateForm his = await FormAsync(Sami, id);
            his.PortfolioIds = [];
            await Templates(Sami).ChangeTemplateAsync(his, Ct);
            hers.Version = (await Templates(Mona).GetTemplateAsync(id, Ct)).Version;
        }

        await Portfolios(_rami).SetVisibilityAsync(new PortfolioVisibilityForm { PortfolioId = portfolio, Visibility = ItemVisibility.Private }, Ct);
        hers.Name = "Hers";
        await Templates(Mona).ChangeTemplateAsync(hers, Ct);

        ProjectTemplateDetail seen = await Templates(Mona).GetTemplateAsync(id, Ct);
        Assert.Equal(("Hers", 0, isTakenOutMeanwhile ? 0 : 1), (seen.Name, seen.Portfolios.Count, seen.PrivatePortfolioCount));
    }

    [Fact]
    public async Task Search_finds_no_template()
    {
        long id = await Templates(Mona).CreateTemplateAsync(New("Zanzibar"), Ct);
        ProjectTemplateForm form = await FormAsync(Mona, id);
        form.Sections = [new TemplateSectionAnswer(null, "Zanzibar")];
        await Templates(Mona).ChangeTemplateAsync(form, Ct);
        await Templates(Mona).DescribeTemplateAsync(new ProjectTemplateDescriptionForm { TemplateId = id, Description = "All about Zanzibar." }, Ct);
        ISearchService search = Workspace.Server.Api<ISearchService>(Mona.Browser);

        SearchResults results = await search.SearchAsync(new SearchForm { Text = "Zanzibar" }, Ct);

        Assert.True(results.IsEmpty);
        foreach (SearchOperator typed in Enum.GetValues<SearchOperator>())
            Assert.Empty(await search.SuggestAsync(new SearchSuggestForm { Operator = typed, Text = "Zanzibar" }, Ct));
    }

    [Fact]
    public async Task A_team_lists_its_own_templates_that_the_reader_may_use()
    {
        await Templates(Mona).CreateTemplateAsync(New("Launch"), Ct);
        NewProjectTemplateForm hidden = New("Hidden");
        hidden.Visibility = ItemVisibility.Private;
        await Templates(Mona).CreateTemplateAsync(hidden, Ct);
        await Templates(_huda).CreateTemplateAsync(new NewProjectTemplateForm { Name = "Flight", TeamId = _air }, Ct);

        Assert.Equal(["Hidden", "Launch"], (await Templates(Mona).GetTeamTemplatesAsync(_cast.ArtId, Ct)).Select(template => template.Name));
        Assert.Equal(["Launch"], (await Templates(_huda).GetTeamTemplatesAsync(_cast.ArtId, Ct)).Select(template => template.Name));
        Assert.Equal(["Flight"], (await Templates(Mona).GetTeamTemplatesAsync(_air, Ct)).Select(template => template.Name));
    }

    [Fact]
    public async Task A_description_saves_by_itself_beside_a_form_that_is_open_and_marks_who_changed_the_template()
    {
        long id = await Templates(Mona).CreateTemplateAsync(New("Launch"), Ct);
        ProjectTemplateForm open = await FormAsync(Mona, id);

        SavedDescription saved = await Templates(Sami).DescribeTemplateAsync(new ProjectTemplateDescriptionForm { TemplateId = id, Description = "Ship **it**" }, Ct);
        open.Name = "Launch day";
        await Templates(Mona).ChangeTemplateAsync(open, Ct);
        await Templates(Sami).DescribeTemplateAsync(new ProjectTemplateDescriptionForm { TemplateId = id, Description = "Ship **all**" }, Ct);

        Assert.Equal(("Ship **it**", "<p dir=\"ltr\">Ship <strong>it</strong></p>\n"), (saved.Description, saved.DescriptionHtml));
        ProjectTemplateDetail seen = await Templates(Mona).GetTemplateAsync(id, Ct);
        Assert.Equal(("Launch day", "Ship **all**", saved.Version + 1, "Sami Nasser"), (seen.Name, seen.Description, seen.DescriptionVersion, seen.LastChange!.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProjectTemplate, () => Templates(Mona).DescribeTemplateAsync(new ProjectTemplateDescriptionForm { TemplateId = 987654, Description = "x" }, Ct));
    }

    [Fact]
    public async Task Two_saves_of_one_version_at_once_leave_one()
    {
        long id = await Templates(Mona).CreateTemplateAsync(New("Launch"), Ct);
        ProjectTemplateForm hers = await FormAsync(Mona, id);
        ProjectTemplateForm his = await FormAsync(Sami, id);
        hers.Tags = [new TemplateTagAnswer(null, "Shared")];
        his.Tags = hers.Tags;
        Refusal?[] outcomes = new Refusal?[2];

        await Workspace.WhileHeldAsync($"SELECT 1 FROM project_templates WHERE id = {id} FOR UPDATE",
            async () => outcomes[0] = await TestWorkspace.OutcomeAsync(() => Templates(Mona).ChangeTemplateAsync(hers, Ct)),
            async () => outcomes[1] = await TestWorkspace.OutcomeAsync(() => Templates(Sami).ChangeTemplateAsync(his, Ct)));

        Assert.Single(outcomes, outcome => outcome is null);
        Assert.Single(outcomes, outcome => outcome == Refusal.ProjectTemplateSavedMeanwhile);
    }

    [Fact]
    public async Task Those_who_may_change_a_template_read_who_changed_it_last_and_using_it_changes_nothing()
    {
        long id = await Templates(Mona).CreateTemplateAsync(New("Launch"), Ct);
        DateTimeOffset madeAt = Workspace.Server.Clock.GetUtcNow();
        Workspace.Server.Clock.Advance(TimeSpan.FromHours(2));
        await Templates(Sami).CreateProjectAsync(Using(id, (Sami, _cast.ArtId)), Ct);

        Assert.Equal(new LastChange("Mona Al-Saud", madeAt, true), (await Templates(Sami).GetTemplateAsync(id, Ct)).LastChange);

        await Templates(Sami).ChangeTemplateAsync(await FormAsync(Sami, id), Ct);

        Assert.Equal(new LastChange("Sami Nasser", Workspace.Server.Clock.GetUtcNow(), false), (await Templates(Mona).GetTemplateAsync(id, Ct)).LastChange);
        Assert.Null((await Templates(Omar).GetTemplateAsync(id, Ct)).LastChange);
    }

    [Fact]
    public async Task Changing_or_deleting_a_template_leaves_the_projects_made_from_it_as_they_are()
    {
        long template = await SaveAsync(await SetUpProjectAsync(), (Mona, _cast.ArtId));
        long made = (await Templates(Mona).CreateProjectAsync(Using(template, (Mona, _cast.ArtId)), Ct)).ProjectId;
        ProjectTemplateForm form = await FormAsync(Mona, template);
        (form.Sections, form.Fields, form.Tags) = ([], [], []);

        await Templates(Mona).ChangeTemplateAsync(form, Ct);
        await Templates(Mona).DeleteTemplateAsync(template, Ct);

        Assert.True((await InBuildAsync(made)).Conditions[0].NamedIds()[0] > 0);
        Assert.Single(await Mona.Fields.GetProjectFieldsAsync(made, Ct));
        Assert.Single(await Mona.Tags.GetProjectTagsAsync(made, Ct));
    }

    [Fact]
    public async Task Using_a_template_follows_the_rules_for_new_projects()
    {
        long delivery = await SaveAsync(await SetUpProjectAsync(), (Mona, _cast.ArtId));
        long backlog = await BacklogTemplateAsync();
        ProjectFromTemplateForm nameless = Using(delivery, (Mona, _cast.ArtId));
        nameless.Name = " ";
        ProjectFromTemplateForm backwards = Using(delivery, (Mona, _cast.ArtId));
        (backwards.StartDate, backwards.TargetFinish) = (MONDAY.AddDays(2), MONDAY);
        ProjectFromTemplateForm dated = Using(backlog, (Mona, _cast.ArtId));
        dated.StartDate = MONDAY;

        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Templates(_huda).CreateProjectAsync(Using(delivery, (_huda, _cast.ArtId)), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Templates(Mona).CreateProjectAsync(Using(delivery, (Mona, 0)), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectOwnerNotInTeam, () => Templates(Mona).CreateProjectAsync(Using(delivery, (Omar, _cast.ArtId)), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingProjectName, () => Templates(Mona).CreateProjectAsync(nameless, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectStartAfterTargetFinish, () => Templates(Mona).CreateProjectAsync(backwards, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectDatesNeedDeliveryProject, () => Templates(Mona).CreateProjectAsync(dated, Ct));
        Assert.DoesNotContain(await Mona.Projects.GetProjectsAsync(Ct), project => project.Name == nameof(Using));

        ProjectFromTemplateForm good = Using(delivery, (_huda, _air));
        (good.StartDate, good.TargetFinish) = (MONDAY, MONDAY.AddDays(30));
        long made = (await Templates(_huda).CreateProjectAsync(good, Ct)).ProjectId;

        ProjectDetail project = await _huda.Projects.GetProjectAsync(new ProjectQuery { ProjectId = made, IsHeaderOnly = true }, Ct);
        Assert.Equal((nameof(Using), "Air", MONDAY, MONDAY.AddDays(30)), (project.Name, project.TeamName, project.Dates.Start, project.Dates.TargetFinish));
    }

    [Fact]
    public async Task The_owner_and_the_members_of_a_project_made_from_a_template_are_each_told_once()
    {
        long source = await SetUpProjectAsync();
        await Mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = source, PersonId = Sami.Id }, Ct);
        await DescribeAsync(source, $"Ask [Huda](hasana:person/{_huda.Id}), [Sami](hasana:person/{Sami.Id}) or [Omar](hasana:person/{Omar.Id}).");
        long template = await SaveAsync(source, (Mona, _cast.ArtId));
        int hudaMentioned = await Workspace.ToldAsync(_huda, NoticeKind.MentionedInProject);
        int samiMentioned = await Workspace.ToldAsync(Sami, NoticeKind.MentionedInProject);
        int hudaTold = await Workspace.ToldAsync(_huda, NoticeKind.AddedToProject);
        int samiTold = await Workspace.ToldAsync(Sami, NoticeKind.AddedToProject);

        await Templates(Mona).CreateProjectAsync(Using(template, (Sami, _cast.ArtId)), Ct);

        Assert.Equal(1, await Workspace.ToldAsync(Sami, NoticeKind.NamedProjectOwner));
        Assert.Equal(samiTold, await Workspace.ToldAsync(Sami, NoticeKind.AddedToProject));
        Assert.Equal(hudaTold + 1, await Workspace.ToldAsync(_huda, NoticeKind.AddedToProject));
        Assert.Equal(hudaMentioned, await Workspace.ToldAsync(_huda, NoticeKind.MentionedInProject));
        Assert.Equal(samiMentioned, await Workspace.ToldAsync(Sami, NoticeKind.MentionedInProject));
    }

    [Theory]
    [InlineData(LeadPart.None)]
    [InlineData(LeadPart.Owner)]
    [InlineData(LeadPart.Member)]
    [InlineData(LeadPart.Mentioned)]
    public async Task A_project_made_past_its_Target_finish_tells_its_owner_and_the_lead_once_each(LeadPart part)
    {
        if (part == LeadPart.Member)
            await Mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = _cast.ProjectId, PersonId = Sami.Id }, Ct);

        if (part == LeadPart.Mentioned)
            await DescribeAsync(_cast.ProjectId, $"Ask [Sami](hasana:person/{Sami.Id}).");

        long template = await SaveAsync(_cast.ProjectId, (Mona, _cast.ArtId));
        TestWorkspace.Member owner = part == LeadPart.Owner ? Sami : _cast.Dina;
        ProjectFromTemplateForm form = Using(template, (owner, _cast.ArtId));
        form.TargetFinish = MONDAY.AddDays(-3);

        long made = (await Templates(Mona).CreateProjectAsync(form, Ct)).ProjectId;
        await Workspace.Server.RunCheckAsync<PastTargetFinishWorker>();

        NoticeKind toLead = part switch
        {
            LeadPart.Owner => NoticeKind.NamedProjectOwner,
            LeadPart.Member => NoticeKind.AddedToProject,
            LeadPart.Mentioned => NoticeKind.MentionedInProject,
            _ => NoticeKind.PastTargetFinish,
        };
        Assert.Equal([toLead], await ToldOfAsync(Sami, made));
        Assert.Equal([NoticeKind.NamedProjectOwner], await ToldOfAsync(owner, made));
    }

    [Fact]
    public async Task The_owner_is_picked_from_those_who_work_on_the_chosen_teams_projects()
    {
        Assert.Equal(["Dina Saleh", "Lina Farouk", "Mona Al-Saud", "Sami Nasser"], (await Templates(Mona).GetOwnerCandidatesAsync(_cast.ArtId, Ct)).Select(person => person.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Templates(_huda).GetOwnerCandidatesAsync(_cast.ArtId, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Templates(_huda).GetOwnerCandidatesAsync(0, Ct));
    }

    private static ProjectFromTemplateForm Using(long templateId, (TestWorkspace.Member Owner, long TeamId) asked) => new() { TemplateId = templateId, Name = nameof(Using), TeamId = asked.TeamId, OwnerId = asked.Owner.Id };

    private static SavedViewTarget PageOf(long projectId) => new() { Page = SavedViewPage.Project, ProjectId = projectId };

    private NewProjectTemplateForm New(string name) => new() { Name = name, TeamId = _cast.ArtId };

    private Task<long> BacklogTemplateAsync()
    {
        NewProjectTemplateForm form = New("Upkeep");
        form.Kind = ProjectKind.Backlog;
        return Templates(Mona).CreateTemplateAsync(form, Ct);
    }

    private PortfolioItemsForm Listing(long portfolioId) => new() { PortfolioId = portfolioId, AddedProjectIds = [_cast.ProjectId] };

    private async Task<ProjectTemplateForm> FormAsync(TestWorkspace.Member member, long templateId) => ProjectTemplateForm.From(await Templates(member).GetTemplateAsync(templateId, Ct));

    private Task<long> SaveAsync(long projectId, (TestWorkspace.Member By, long TeamId) place) =>
        Templates(place.By).SaveProjectAsTemplateAsync(new ProjectAsTemplateForm { ProjectId = projectId, Name = "Launch", TeamId = place.TeamId }, Ct);

    /// <summary>Gives the project of the cast <paramref name="fields" /> as the import from Asana does, past any limit.</summary>
    private async Task ImportAsync(IEnumerable<CustomField> fields)
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        foreach (CustomField field in fields)
        {
            field.ProjectId = _cast.ProjectId;
            db.CustomFields.Add(field);
        }

        await db.SaveChangesAsync(Ct);
    }

    private Task<long> PortfolioAsync(TestWorkspace.Member lead, (string Name, long TeamId, ItemVisibility Visibility) asked) =>
        Portfolios(lead).CreatePortfolioAsync(new NewPortfolioForm { Name = asked.Name, TeamId = asked.TeamId, Visibility = asked.Visibility }, Ct);

    /// <summary>A Private Delivery project of Art with two sections, a task, a Custom field, a Tag, Huda as its member, dates and settings of its own.</summary>
    private async Task<long> SetUpProjectAsync()
    {
        long id = await Mona.CreateProjectAsync("Winter release", (_cast.ArtId, ItemVisibility.Private));
        await Mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = id, Name = "Design" }, Ct);
        await Mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = id, Name = "Build" }, Ct);
        await Mona.QuickAddAsync(id, "Paint the ship");
        await Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = id, Name = "Risk", Kind = CustomFieldKind.Dropdown, OptionNames = ["Low", "High"] }, Ct);
        await Mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = id, Name = "Urgent" }, Ct);
        await Mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = id, PersonId = _huda.Id }, Ct);
        await Mona.Projects.SetShiftModeAsync(new ShiftModeForm { ProjectId = id, ShiftMode = ShiftMode.MaintainBuffer }, Ct);
        await Statuses(Mona).SetCadenceAsync(new StatusCadenceForm { ProjectId = id, Cadence = StatusCadence.Monthly }, Ct);
        await Mona.Projects.SetDatesAsync(new ProjectDatesForm { ProjectId = id, Start = new DateUpdate(MONDAY), TargetFinish = new DateUpdate(MONDAY.AddDays(9)) }, Ct);
        await DescribeAsync(id, "What it is for.");
        return id;
    }

    private Task DescribeAsync(long projectId, string description) =>
        Overviews(Mona).DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = projectId, Description = description, IsLeaving = true }, Ct);

    private Task DeactivateAsync(TestWorkspace.Member person) => Workspace.Server.Api<IPersonService>(Workspace.Admin.Browser).DeactivateAsync(person.Id, Ct);

    /// <summary>The filter for tasks in the section Build of the project with <paramref name="projectId" />.</summary>
    private async Task<FilterGroup> InBuildAsync(long projectId)
    {
        ProjectDetail project = await Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = projectId }, Ct);
        long sectionId = project.Sections.Single(section => section.Name == "Build").Id!.Value;
        return new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Section, Operator = FilterOperator.Is, Values = [$"{sectionId}"] }] };
    }

    private async Task<SavedViewSettings> SettingsOfAsync(long projectId, long viewId) =>
        (await Views(Mona).GetViewAsync(new ViewReference { Target = PageOf(projectId), ViewId = viewId }, Ct)).View!.Settings;

    /// <summary>What <paramref name="member" /> was told about the project with <paramref name="projectId" />.</summary>
    private async Task<List<NoticeKind>> ToldOfAsync(TestWorkspace.Member member, long projectId)
    {
        List<NoticeKind> told = new();
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
            told.AddRange((await Workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, Ct)).Where(item => item.ProjectId == projectId).Select(item => item.Kind));

        return told;
    }

    private IProjectTemplateService Templates(TestWorkspace.Member member) => Workspace.Server.Api<IProjectTemplateService>(member.Browser);

    private IPortfolioService Portfolios(TestWorkspace.Member member) => Workspace.Server.Api<IPortfolioService>(member.Browser);

    private IProjectOverviewService Overviews(TestWorkspace.Member member) => Workspace.Server.Api<IProjectOverviewService>(member.Browser);

    private IStatusUpdateService Statuses(TestWorkspace.Member member) => Workspace.Server.Api<IStatusUpdateService>(member.Browser);

    private ISavedViewService Views(TestWorkspace.Member member) => Workspace.Server.Api<ISavedViewService>(member.Browser);

    /// <summary>What Sami, who leads Art, is to the project made.</summary>
    public enum LeadPart
    {
        None,
        Owner,
        Member,
        Mentioned,
    }
}
