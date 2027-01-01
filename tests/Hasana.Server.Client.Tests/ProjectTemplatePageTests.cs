using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Changes;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectTemplatePageTests : LocalisedContextBase
{
    private readonly StubBrowserTextArea _textArea = new();
    private readonly StubChangeFeed _changes = new();
    private ProjectTemplateDetail _template = TemplateAnswers.Release();

    public ProjectTemplatePageTests()
    {
        Services.AddSingleton<IBrowserTextArea>(_textArea);
        Services.AddSingleton<IChangeFeed>(_changes);
        TemplateAnswers.LetWorkOnProjects(Server);
        TemplateAnswers.AnswerParts(Server, TemplateAnswers.PARTS);
        Server.Answer<IProjectTemplateService, ProjectTemplateDetail>(service => service.GetTemplateAsync(0, default), () => _template);
        Server.Answer<IProjectTemplateService>(service => service.ChangeTemplateAsync(default!, default));
        Server.Answer<IProjectTemplateService>(service => service.DeleteTemplateAsync(0, default));
    }

    [Theory]
    [InlineData("en", "Template for: Delivery project", "Changed by Sara,", "Save template", "1 private portfolio", "Deactivated, so left out of new projects: Omar Haddad")]
    [InlineData("ar", "قالب لـ: مشروع تسليم", "آخر تعديل بواسطة Sara،", "حفظ القالب", "محفظة خاصة واحدة", "حساباتهم معطّلة، لذا لا يُضافون إلى المشاريع الجديدة: Omar Haddad")]
    public void The_editor_speaks_its_language(string code, string kind, string change, string save, string count, string deactivated)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectTemplatePage> page = Show();

        Assert.Equal("إصدار", page.Find("h1 bdi").TextContent);
        Assert.Equal(kind, page.Find(".page-facts span").TextContent);
        Assert.StartsWith(change, page.Find("#last-change").TextContent, StringComparison.Ordinal);
        Assert.NotEmpty(page.Find("#last-change time").GetAttribute("title")!);
        Assert.Equal((save, count, deactivated), (page.Find("#save-template").TextContent, page.Find("#private-portfolio-count").TextContent, page.Find("#deactivated-members").TextContent));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_reader_sees_what_it_holds_and_no_way_to_change_it(string code)
    {
        UseLanguage(code);
        _template = _template with { CanChange = false, LastChange = null };

        IRenderedComponent<ProjectTemplatePage> page = Show();

        Assert.Equal(["To do", "مراجعة"], page.FindAll("#template-section-list li").Select(row => row.TextContent.Trim()));
        Assert.Equal(["Platform", "Points"], page.FindAll("#template-field-list li > span > bdi:first-child").Select(name => name.TextContent));
        Assert.Equal("Bug", page.Find("#template-tag-list bdi").TextContent);
        Assert.Equal(["Board first", "Plan"], page.FindAll("#template-view-list bdi").Select(name => name.TextContent));
        Assert.Single(page.FindAll("#template-portfolio-list li"));
        Assert.NotNull(page.Find("#private-portfolio-count"));
        Assert.Empty(page.FindAll("#template-form, #save-template, #delete-template, #last-change"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void The_editor_shows_the_template_while_it_still_reads_what_there_is_to_pick()
    {
        Server.Hold<ITeamService, TeamList>(service => service.GetTeamsAsync(default));

        Assert.Equal("إصدار", Show().Find("#template-name").GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", "Changed by Yusuf,")]
    [InlineData("ar", "آخر تعديل بواسطة Yusuf،")]
    public async Task The_description_saves_itself_and_leaves_the_other_answers_as_they_were_typed(string code, string change)
    {
        UseLanguage(code);
        Server.Answer<IProjectTemplateService, SavedDescription>(service => service.DescribeTemplateAsync(default!, default), new SavedDescription("Ship it", "<p>Ship it</p>", 1));
        IRenderedComponent<ProjectTemplatePage> page = Render<ProjectTemplatePage>(parameters => parameters
            .Add(template => template.TemplateId, TemplateAnswers.RELEASE)
            .AddCascadingValue(new SignedInPerson(70, "Yusuf", false, true)));
        page.Find("#template-name").Change("Typed");
        page.Find("#edit-template-description").Click();
        page.Find("#template-description").Input("Ship it");

        await page.LeaveTextAsync(_textArea, "template-description");

        ProjectTemplateDescriptionForm sent = Assert.Single(Server.Sent<IProjectTemplateService, ProjectTemplateDescriptionForm>(service => service.DescribeTemplateAsync(default!, default)));
        Assert.Equal((TemplateAnswers.RELEASE, "Ship it"), (sent.TemplateId, sent.Description));
        Assert.Equal("Ship it", page.Find("#template-description-text").TextContent.Trim());
        Assert.Equal("Typed", page.Find("#template-name").GetAttribute("value"));
        Assert.StartsWith(change, page.Find("#last-change").TextContent, StringComparison.Ordinal);
        Assert.Empty(Server.CallsTo<IProjectTemplateService>(service => service.ChangeTemplateAsync(default!, default)));
        AssertFitsAPhone(page);
    }

    [Fact]
    public async Task A_picture_shows_once_its_scan_ended_and_the_answers_typed_stay()
    {
        IRenderedComponent<ProjectTemplatePage> page = Render<ProjectTemplatePage>(parameters => parameters
            .Add(template => template.TemplateId, TemplateAnswers.RELEASE)
            .AddCascadingValue(new SignedInPerson(70, "Yusuf", false, true)));
        page.Find("#template-name").Change("Typed");
        _template = _template with { DescriptionHtml = "<p><img src=\"/api/app/attachments/5\" alt=\"hero.png\"></p>" };

        await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Drafts, 70)));

        Assert.Single(page.FindAll("#template-description-text img"));
        Assert.Equal("Typed", page.Find("#template-name").GetAttribute("value"));
    }

    [Fact]
    public void Saving_sends_everything_the_template_holds_with_the_changes()
    {
        IRenderedComponent<ProjectTemplatePage> page = Show();
        page.Find("#template-name").Change("Release");
        page.Find("#template-sections-0-remove").Click();
        page.Find("#template-sections-add").Click();
        page.Find("#template-sections-1").Change("Done");
        page.Find("#template-members-remove-99").Click();
        Assert.Equal(4, page.FindAll("#template-cadence option").Count);
        page.Find("#template-cadence").Change("3");
        page.Find("#template-form").Submit();

        ProjectTemplateForm sent = Sent();
        Assert.Equal((TemplateAnswers.RELEASE, 4, "Release", StatusCadence.Off), (sent.TemplateId, sent.Version, sent.Name, sent.StatusCadence));
        Assert.Equal([new TemplateSectionAnswer(TemplateAnswers.REVIEW, "مراجعة"), new TemplateSectionAnswer(null, "Done")], sent.Sections);
        Assert.Equal([DefaultServerAnswers.HUDA.Id], sent.MemberIds);
        Assert.Equal((2, 1, 2, 1), (sent.Fields.Count, sent.Tags.Count, sent.Views.Count, sent.PortfolioIds.Count));
        Assert.Equal(9, sent.Views[0].Settings.WindowDays);
    }

    [Theory]
    [InlineData("en", "A template can have at most 100 custom fields.")]
    [InlineData("ar", "لا يزيد القالب على 100 حقل مخصص.")]
    public void A_template_with_the_most_fields_it_may_have_takes_another_only_once_one_is_removed(string code, string words)
    {
        UseLanguage(code);
        _template = _template with { Fields = Enumerable.Range(1, 99).Select(id => new TemplateFieldForm { Id = id, Name = $"Field {id}" }).ToList() };
        IRenderedComponent<ProjectTemplatePage> page = Show();

        page.Find("#new-field-name").Change("The last");
        page.Find("#new-field-form").Submit();

        Assert.Equal(words, page.Find("#template-fields-full").TextContent);
        Assert.Empty(page.FindAll("#new-field-open"));
        AssertFitsAPhone(page);
        page.Find("[id^=remove-field-]").Click();
        Assert.NotEmpty(page.FindAll("#new-field-open"));
    }

    [Fact]
    public void Fields_are_added_changed_moved_and_removed()
    {
        IRenderedComponent<ProjectTemplatePage> page = Show();
        page.Find("#new-field-name").Change(" platform ");
        page.Find("#new-field-form").Submit();
        Assert.Contains("already", page.Find("#new-field").TextContent, StringComparison.Ordinal);
        page.Find("#new-field-name").Change("Cost");
        page.Find("#new-field-kind").Change("1");
        page.Find("#new-field-form").Submit();
        page.Find("#edit-field-1-options-0-remove").Click();
        page.Find("#edit-field-1-name").Change("System");
        page.Find("#edit-field-1-form").Submit();
        page.Find("#field-handle-1").KeyDown("ArrowDown");
        page.Find("#remove-field-3").Click();
        page.Find("#template-form").Submit();

        Assert.Equal([("Points", CustomFieldKind.Number, ""), ("System", CustomFieldKind.Dropdown, "Android")],
            Sent().Fields.Select(field => (field.Name, field.Kind, string.Join(",", field.OptionNames))));
    }

    [Theory]
    [InlineData("en", "Add at least one option.")]
    [InlineData("ar", "أضف خيارًا واحدًا على الأقل.")]
    public void A_Dropdown_left_without_options_is_refused_beside_them(string code, string refusal)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectTemplatePage> page = Show();

        while (page.FindAll("#edit-field-1-options-0-remove") is [{ } remove])
            remove.Click();
        page.Find("#edit-field-1-form").Submit();

        Assert.Equal(refusal, page.Find("#edit-field-1-options-refusal").TextContent);
        Assert.Single(page.FindAll("#edit-field-1-form [role=alert]"));
    }

    [Fact]
    public void Tags_are_added_once_and_removed()
    {
        IRenderedComponent<ProjectTemplatePage> page = Show();
        page.Find("#new-template-tag-name").Change("bug");
        page.Find("#new-template-tag-form").Submit();
        Assert.Single(page.FindAll("#template-tags .tag-chip"));
        page.Find("#new-template-tag-name").Change("Art");
        page.Find("#new-template-tag-form").Submit();
        page.Find("#template-tags .tag-chip button").Click();
        page.Find("#template-form").Submit();

        Assert.Equal([new TemplateTagAnswer(null, "Art")], Sent().Tags);
    }

    [Fact]
    public void One_view_is_the_default_and_its_layout_is_the_tab_that_opens()
    {
        IRenderedComponent<ProjectTemplatePage> page = Show();
        page.Find("#new-template-view-open").Click();
        page.Find("#new-template-view-name").Change("Timeline first");
        page.Find("#new-template-view-layout").Change(((int)ViewLayout.Timeline).ToString());
        page.Find("#new-template-view-default").Change(true);
        page.Find("#new-template-view-filter-add").Click();
        page.Find("#new-template-view-form").Submit();
        page.Find("#remove-view-1").Click();
        page.Find("#template-form").Submit();

        Assert.Equal([("Board first", false, ViewLayout.Board, 0), ("Timeline first", true, ViewLayout.Timeline, 1)],
            Sent().Views.Select(view => (view.Name, view.IsDefault, view.Settings.Layout, view.Settings.Where?.Conditions.Count ?? 0)));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_list_view_picks_the_tags_and_the_saved_fields_it_shows(string code)
    {
        UseLanguage(code);
        TemplateFieldForm[] fields = [new() { Id = 5, Name = "المنصة", Kind = CustomFieldKind.Text }, new() { Name = "Unsaved", Kind = CustomFieldKind.Text }];
        _template = _template with { Fields = fields };
        IRenderedComponent<ProjectTemplatePage> page = Show();

        page.Find("#template-view-1-open").Click();
        Assert.Single(page.FindAll("[id^=template-view-1-field-]"));
        page.Find("#template-view-1-tags").Change(false);
        page.Find("#template-view-1-field-5").Change(true);
        page.Find("#template-view-1-form").Submit();
        page.Find("#template-form").Submit();

        SavedViewSettings settings = Sent().Views[1].Settings;
        Assert.True(settings.HasTagsHidden);
        Assert.Equal([5L], settings.FieldIds);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Group by")]
    [InlineData("ar", "تجميع حسب")]
    public void A_view_groups_by_one_of_the_saved_Dropdown_fields(string code, string label)
    {
        UseLanguage(code);
        _template = _template with
        {
            Fields = [new TemplateFieldForm { Id = 5, Name = "المنصة", Kind = CustomFieldKind.Dropdown, OptionNames = ["Web"] }, new TemplateFieldForm { Id = 6, Name = "Points", Kind = CustomFieldKind.Number }],
        };
        IRenderedComponent<ProjectTemplatePage> page = Show();
        page.Find("#template-view-1-open").Click();
        Assert.Equal(label, page.Find("label:has(#template-view-1-group) .label").TextContent.Trim());
        IElement choice = page.FindAll("#template-view-1-group option").Single(option => option.TextContent.Contains("المنصة", StringComparison.Ordinal));
        Assert.DoesNotContain("Points", page.Find("#template-view-1-group").TextContent);

        page.Find("#template-view-1-group").Change(choice.GetAttribute("value"));
        page.Find("#template-view-1-form").Submit();
        page.Find("#template-form").Submit();

        Assert.Equal(TaskGrouping.ByField(5), Sent().Views[1].Settings.Grouping);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Sort by")]
    [InlineData("ar", "ترتيب حسب")]
    public void A_view_sorts_by_one_of_the_saved_fields(string code, string label)
    {
        UseLanguage(code);
        _template = _template with { Fields = [new TemplateFieldForm { Id = 6, Name = "Points", Kind = CustomFieldKind.Number }] };
        _template.Views[1].Settings.Ordering = TaskOrdering.ByField(99);
        IRenderedComponent<ProjectTemplatePage> page = Show();
        page.Find("#template-view-1-open").Click();
        Assert.Equal(label, page.Find("label:has(#template-view-1-sort) .label").TextContent.Trim());
        Assert.Empty(page.FindAll("#template-view-1-descending"));

        page.Find("#template-view-1-sort").Change(page.FindAll("#template-view-1-sort option").Single(option => option.TextContent == "Points").GetAttribute("value"));
        page.Find("#template-view-1-descending").Change(true);
        page.Find("#template-view-1-form").Submit();
        page.Find("#template-form").Submit();

        Assert.Equal(TaskOrdering.ByField(6, isDescending: true), Sent().Views[1].Settings.Ordering);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_view_grouped_by_a_field_that_is_gone_opens_without_grouping()
    {
        _template.Views[0].Settings.Grouping = TaskGrouping.ByField(99);
        IRenderedComponent<ProjectTemplatePage> page = Show();
        page.Find("#template-view-0-open").Click();
        Assert.Equal("No grouping", page.Find("#template-view-0-group option[selected]").TextContent);

        page.Find("#template-view-0-form").Submit();
        page.Find("#template-form").Submit();

        Assert.Equal(TaskGrouping.NONE, Sent().Views[0].Settings.Grouping);
    }

    [Fact]
    public void Changing_a_view_keeps_what_the_dialog_does_not_show()
    {
        IRenderedComponent<ProjectTemplatePage> page = Show();
        page.Find("#template-view-0-open").Click();
        page.Find("#template-view-0-name").Change("Boards");
        page.Find("#template-view-0-form").Submit();
        page.Find("#template-form").Submit();

        TemplateViewForm view = Sent().Views[0];
        Assert.Equal(("Boards", true, 9), (view.Name, view.IsDefault, view.Settings.WindowDays));
    }

    [Fact]
    public void A_template_for_a_backlog_has_no_cadence_and_no_timeline()
    {
        _template = _template with { Kind = ProjectKind.Backlog };

        IRenderedComponent<ProjectTemplatePage> page = Show();

        Assert.Empty(page.FindAll("#template-cadence"));
        Assert.DoesNotContain("Timeline", page.FindAll("#new-template-view-layout option").Select(option => option.TextContent));
    }

    [Theory]
    [InlineData("en", "Omar saved this template", "Save mine over it", "Drop mine and see theirs")]
    [InlineData("ar", "حُفظ هذا القالب بواسطة Omar", "حفظ نسختي فوقه", "ترك نسختي وعرض المحفوظ")]
    public void Someone_elses_save_is_asked_about_each_time_before_it_is_replaced(string code, string who, string mine, string theirs)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectTemplatePage> page = Show();
        page.Find("#template-name").Change("Mine");
        SaveMeanwhile(5);

        page.Find("#template-form").Submit();

        Assert.StartsWith(who, page.Find("#template-saved-meanwhile span").TextContent, StringComparison.Ordinal);
        Assert.Equal((mine, theirs), (page.Find("#save-mine").TextContent.Trim(), page.Find("#see-theirs").TextContent.Trim()));
        Assert.Equal("Mine", page.Find("#template-name").GetAttribute("value"));

        SaveMeanwhile(6);
        page.Find("#save-mine").Click();
        Assert.NotNull(page.Find("#template-saved-meanwhile"));

        Server.Answer<IProjectTemplateService>(service => service.ChangeTemplateAsync(default!, default));
        page.Find("#save-mine").Click();

        Assert.Equal([4, 5, 6], Server.Sent<IProjectTemplateService, ProjectTemplateForm>(service => service.ChangeTemplateAsync(default!, default)).Select(form => form.Version));
        Assert.Empty(page.FindAll("#template-saved-meanwhile"));
    }

    [Theory]
    [InlineData("en", "This template is private. Once it is public,")]
    [InlineData("ar", "هذا القالب خاص. إذا أصبح عامًا")]
    public void Making_a_private_template_public_warns_first(string code, string warning)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectTemplatePage> page = Show();
        Assert.Empty(page.FindAll("#template-visibility-warning"));

        page.Find("#template-visibility").Change("0");

        Assert.StartsWith(warning, page.Find("#template-visibility-warning").TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(page);
        page.Find("#template-visibility").Change("1");
        Assert.Empty(page.FindAll("#template-visibility-warning"));
    }

    [Fact]
    public void Saving_mine_over_a_template_someone_made_private_warns_that_it_goes_public()
    {
        _template = _template with { Visibility = ItemVisibility.Public };
        IRenderedComponent<ProjectTemplatePage> page = Show();
        page.Find("#template-visibility").Change("1");
        page.Find("#template-visibility").Change("0");
        Assert.Empty(page.FindAll("#template-visibility-warning"));
        _template = _template with { Visibility = ItemVisibility.Private };
        SaveMeanwhile(5);

        page.Find("#template-form").Submit();

        Assert.StartsWith("This template is private.", page.Find("#save-mine-public").TextContent, StringComparison.Ordinal);
        page.Find("#template-visibility").Change("1");
        Assert.Empty(page.FindAll("#save-mine-public"));
    }

    [Fact]
    public void Save_is_off_while_the_answers_are_sent_the_first_time_and_over_someone_elses()
    {
        IRenderedComponent<ProjectTemplatePage> page = Show();
        SaveMeanwhile(5);
        page.Find("#template-form").Submit();
        TaskCompletionSource<object?> held = Server.Hold<IProjectTemplateService>(service => service.ChangeTemplateAsync(default!, default));

        page.Find("#save-mine").Click();
        page.Find("#template-form").Submit();

        Assert.True(page.Find("#save-template").HasAttribute("disabled"));
        Assert.Equal(2, Server.CallsTo<IProjectTemplateService>(service => service.ChangeTemplateAsync(default!, default)).Count);
        held.SetResult(null);
        page.WaitForAssertion(() => Assert.False(page.Find("#save-template").HasAttribute("disabled")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Every_element_id_is_on_the_page_once_when_a_project_was_made_in_part(bool canChange)
    {
        _template = _template with { CanChange = canChange };
        Server.Answer<IProjectTemplateService, IReadOnlyList<ProjectTemplateSummary>>(service => service.GetTemplatesAsync(default), TemplateAnswers.TEMPLATES);
        Server.Answer<IProjectTemplateService, long, IReadOnlyList<PersonSummary>>(service => service.GetOwnerCandidatesAsync(0, default), _ => [DefaultServerAnswers.HUDA]);
        Server.Answer<IProjectTemplateService, ProjectFromTemplate>(service => service.CreateProjectAsync(default!, default), new ProjectFromTemplate(301, ["Omar"], ["Games"], 1));
        IRenderedComponent<ProjectTemplatePage> page = Show();
        page.Find("#project-name").Change("Release 2");
        page.Pick("project-owner", 0);
        page.Find("#use-template-form").Submit();

        Assert.NotNull(page.Find("#not-added-private-portfolios"));
        Assert.Empty(page.FindAll("[id]").GroupBy(element => element.Id).Where(group => group.Count() > 1).Select(group => group.Key));
    }

    [Theory]
    [InlineData("en", "Filter")]
    [InlineData("ar", "تصفية")]
    public void The_filter_of_a_view_is_a_named_group(string code, string name)
    {
        UseLanguage(code);

        Assert.Equal(name, Show().Find("#new-template-view-filter").Closest("fieldset")!.QuerySelector("legend")!.TextContent);
    }

    [Fact]
    public void Portfolios_are_picked_and_taken_off()
    {
        IRenderedComponent<ProjectTemplatePage> page = Show();
        page.Find($"#template-portfolios-remove-{DefaultServerAnswers.PORTFOLIOS[0].Id}").Click();
        Assert.Empty(page.FindAll("#template-portfolios-picked"));
        page.Pick("template-portfolios", 1);
        page.Find("#template-form").Submit();

        Assert.Equal([DefaultServerAnswers.PORTFOLIOS[1].Id], Sent().PortfolioIds);
        Assert.Equal([DefaultServerAnswers.PORTFOLIOS[0].Id], Sent().ReadPortfolioIds);
    }

    [Fact]
    public void Dropping_mine_shows_what_someone_else_saved()
    {
        IRenderedComponent<ProjectTemplatePage> page = Show();
        page.Find("#template-name").Change("Mine");
        SaveMeanwhile(5);
        page.Find("#template-form").Submit();

        page.Find("#see-theirs").Click();

        Assert.Equal("Theirs", page.Find("#template-name").GetAttribute("value"));
        Assert.Empty(page.FindAll("#template-saved-meanwhile"));
    }

    [Theory]
    [InlineData("en", "This template was deleted, or you can't see it. Nothing was saved.")]
    [InlineData("ar", "حُذف هذا القالب أو لا يمكنك رؤيته. لم يُحفظ شيء.")]
    public void Saving_a_deleted_template_says_so_and_keeps_what_was_typed(string code, string message)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectTemplatePage> page = Show();
        page.Find("#template-name").Change("Mine");
        Server.Refuse<IProjectTemplateService>(service => service.ChangeTemplateAsync(default!, default), Refusal.UnknownProjectTemplate);

        page.Find("#template-form").Submit();

        Assert.Contains(message, page.Find("#template-form").TextContent, StringComparison.Ordinal);
        Assert.Equal("Mine", page.Find("#template-name").GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", "The projects made from it stay as they are. A workspace admin can restore it for 30 days. Nobody is told.")]
    [InlineData("ar", "وتبقى المشاريع المُنشأة منه كما هي. يستطيع مسؤول مساحة العمل استعادته خلال 30 يومًا. ولا يُبلَّغ أحد.")]
    public void Deleting_asks_first_and_goes_to_the_team(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectTemplatePage> page = Show();
        Assert.EndsWith(words, page.Find("#delete-template-dialog p").TextContent.Trim(), StringComparison.Ordinal);
        Assert.Empty(Server.CallsTo<IProjectTemplateService>(service => service.DeleteTemplateAsync(0, default)));

        page.Find("#delete-template-confirm").Click();

        Assert.Equal(TemplateAnswers.RELEASE, Assert.Single(Server.Sent<IProjectTemplateService, long>(service => service.DeleteTemplateAsync(0, default))));
        Assert.EndsWith($"/teams/{DefaultServerAnswers.ART}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Theory]
    [InlineData("en", "This template does not exist.")]
    [InlineData("ar", "هذا القالب غير موجود.")]
    public void A_template_out_of_sight_does_not_exist(string code, string message)
    {
        UseLanguage(code);
        Server.Refuse<IProjectTemplateService, ProjectTemplateDetail>(service => service.GetTemplateAsync(0, default), Refusal.UnknownProjectTemplate);

        Assert.Equal(message, Show().Find("h1").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "New template", "Only people who work on the owning team's projects can see and use it.")]
    [InlineData("ar", "قالب جديد", "لا يراه ولا يستخدمه إلا من يعملون على مشاريع الفريق المالك.")]
    public void A_team_lists_its_templates_and_makes_one_from_nothing(string code, string title, string hint)
    {
        UseLanguage(code);
        Server.Answer<IProjectTemplateService, long, IReadOnlyList<ProjectTemplateSummary>>(service => service.GetTeamTemplatesAsync(0, default),
            teamId => TemplateAnswers.TEMPLATES.Where(template => template.TeamId == teamId).ToList());
        Server.Answer<IProjectTemplateService, long>(service => service.CreateTemplateAsync(default!, default), 73);
        IRenderedComponent<TeamPage> page = Render<TeamPage>(parameters => parameters.Add(team => team.TeamId, DefaultServerAnswers.ART));

        Assert.Equal("/project-templates/71", Assert.Single(page.FindAll("#team-templates a")).GetAttribute("href"));
        Assert.Equal(title, page.Find("#new-template-title").TextContent);
        page.Find("#new-template-name").Change("Sprint");
        page.Find("#new-template-visibility").Change("1");
        Assert.Equal(hint, page.Find("#new-template-visibility-hint").TextContent);
        page.Find("#new-template-form").Submit();

        NewProjectTemplateForm sent = Assert.Single(Server.Sent<IProjectTemplateService, NewProjectTemplateForm>(service => service.CreateTemplateAsync(default!, default)));
        Assert.Equal(("Sprint", (long?)DefaultServerAnswers.ART, ItemVisibility.Private, ProjectKind.Delivery), (sent.Name, sent.TeamId, sent.Visibility, sent.Kind));
        Assert.EndsWith("/project-templates/73", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Only_someone_who_works_on_a_teams_projects_is_offered_to_use_it(string code)
    {
        UseLanguage(code);
        Server.Answer<IProjectTemplateService, IReadOnlyList<ProjectTemplateSummary>>(service => service.GetTemplatesAsync(default), TemplateAnswers.TEMPLATES);
        Server.Answer<IProjectTemplateService, IReadOnlyList<PersonSummary>>(service => service.GetOwnerCandidatesAsync(0, default), Array.Empty<PersonSummary>());
        Assert.NotEmpty(Show().FindAll("#use-template-open"));
        DefaultServerAnswers.AnswerRights(Server, _ => TeamRights.NONE);

        IRenderedComponent<ProjectTemplatePage> page = Show();

        Assert.NotEmpty(page.FindAll("h1"));
        Assert.Empty(page.FindAll("#use-template-open, #use-template"));
    }

    [Fact]
    public void A_retired_team_is_offered_no_template_saved_from_a_project()
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.Retiring(DefaultServerAnswers.TeamListWithRights(_ => TemplateAnswers.WORKS_ON_PROJECTS), DefaultServerAnswers.ENGINEERING));
        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));

        page.Find("#project-actions-button").Click();

        Assert.Equal(["Art", "الشخصيات", "Rigging"], page.OptionsOf("save-as-template-team"));
    }

    [Theory]
    [InlineData("en", "Its tasks, dates, Key resources, attached files and history stay behind.", "This project is private.")]
    [InlineData("ar", "أما مهامه وتواريخه وموارده الأساسية وملفاته المرفقة وسجله فلا تنتقل.", "هذا المشروع خاص.")]
    public void Any_reader_saves_a_project_as_a_template_and_is_warned_before_a_private_one_goes_public(string code, string intro, string warning)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { CanEdit = false, Visibility = ItemVisibility.Private });
        Server.Answer<IProjectTemplateService, long>(service => service.SaveProjectAsTemplateAsync(default!, default), 74);
        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));
        page.Find("#project-actions-button").Click();
        Assert.EndsWith(intro, page.Find("#save-as-template-intro").TextContent, StringComparison.Ordinal);
        Assert.Empty(page.FindAll("#save-as-template-visibility-warning"));

        page.Find("#save-as-template-visibility").Change("0");

        Assert.StartsWith(warning, page.Find("#save-as-template-visibility-warning").TextContent, StringComparison.Ordinal);
        page.Find("#save-as-template-form").Submit();
        ProjectAsTemplateForm sent = Assert.Single(Server.Sent<IProjectTemplateService, ProjectAsTemplateForm>(service => service.SaveProjectAsTemplateAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, DefaultServerAnswers.LAUNCH_DETAIL.Name, (long?)DefaultServerAnswers.LAUNCH_DETAIL.TeamId, ItemVisibility.Public),
            (sent.ProjectId, sent.Name, sent.TeamId, sent.Visibility));
        Assert.EndsWith("/project-templates/74", Services.GetRequiredService<NavigationManager>().Uri);
    }

    private IRenderedComponent<ProjectTemplatePage> Show() => Render<ProjectTemplatePage>(parameters => parameters.Add(page => page.TemplateId, TemplateAnswers.RELEASE));

    private ProjectTemplateForm Sent() => Assert.Single(Server.Sent<IProjectTemplateService, ProjectTemplateForm>(service => service.ChangeTemplateAsync(default!, default)));

    /// <summary>Has Omar save the template as <paramref name="version" /> while the page holds an earlier one.</summary>
    private void SaveMeanwhile(int version)
    {
        _template = _template with { Version = version, Name = "Theirs", LastChange = new LastChange("Omar", TemplateAnswers.CHANGED, false) };
        Server.Refuse<IProjectTemplateService>(service => service.ChangeTemplateAsync(default!, default), Refusal.ProjectTemplateSavedMeanwhile);
    }
}
