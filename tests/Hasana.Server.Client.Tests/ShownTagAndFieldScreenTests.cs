using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>The Tags and Custom fields of the tasks of a project's List and Board: "Set up the rig" has four Tags, a Platform and Points, "Review shots" none.</summary>
public sealed class ShownTagAndFieldScreenTests : ProjectPageContextBase
{
    private const long PLATFORM = 12;
    private const long POINTS = 15;
    private const long SHIP_BY = 16;
    private const long EFFORT = 17;
    private const long VIEW = 7;
    private const long GONE = 99;

    private static readonly TagSummary[] TAGS =
        [new(1, "Bug", TagColour.Red), new(2, "عاجل", TagColour.Blue), new(3, "Film", TagColour.Green), new(4, "Later", TagColour.Red)];

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public ShownTagAndFieldScreenTests()
    {
        TaskRowFacets facets = new(TAGS, [new TaskRowValue(PLATFORM, "أندرويد", null), new TaskRowValue(POINTS, null, 2.5m)]);
        SectionView first = DefaultServerAnswers.LAUNCH_DETAIL.Sections[0];
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default), DefaultServerAnswers.LAUNCH_DETAIL with
        {
            Fields = [new FieldColumn(PLATFORM, "Platform", CustomFieldKind.Dropdown), new FieldColumn(POINTS, "Points", CustomFieldKind.Number)],
            Sections = [first with { Tasks = [first.Tasks[0].Showing(facets)] }, DefaultServerAnswers.LAUNCH_DETAIL.Sections[1]],
        });
    }

    [Theory]
    [InlineData("en", "More tags: \u2068Later\u2069")]
    [InlineData("ar", "وسوم أخرى: \u2068Later\u2069")]
    public void Rows_and_cards_show_three_tags_and_count_the_others(string code, string others)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();

        foreach (string path in new[] { ProjectLink.PathOf(DefaultServerAnswers.LAUNCH), ProjectLink.BoardPathOf(DefaultServerAnswers.LAUNCH) })
        {
            Navigation.NavigateTo(path);

            IElement marks = Assert.Single(page.FindAll(".tag-marks"));
            Assert.Equal(["Bug", "عاجل", "Film"], marks.QuerySelectorAll(".tag-chip bdi").Select(name => name.TextContent));
            Assert.Equal(("+1", others), (marks.QuerySelector(".tag-more [aria-hidden]")!.TextContent, marks.QuerySelector(".tag-more .sr-only")!.TextContent));
            Assert.Empty(page.FindAll(".task-cell-field"));
            AssertFitsAPhone(page);
        }
    }

    [Theory]
    [InlineData("en", "Display", "Show on tasks", "Tags")]
    [InlineData("ar", "العرض", "إظهار مع المهام", "الوسوم")]
    public void Picking_a_field_adds_its_column_and_asks_for_its_values(string code, string button, string heading, string tags)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#display-button").Click();
        Assert.Equal((button, heading, tags), (page.Find("#display-button").TextContent.Trim(), page.Find("#fields-heading").TextContent, page.Find("#show-tags").TextContent.Trim()));
        page.Find($"#show-field-{POINTS}").Click();

        Assert.Contains($"fields=tags.{POINTS}", Navigation.Uri, StringComparison.Ordinal);
        Assert.Equal([POINTS], LastLoad().FieldIds);
        Assert.Equal("Points", Assert.Single(page.FindAll(".task-table-head .task-cell-field")).TextContent.Trim());
        Assert.Equal([2.5m.ToString(CultureInfo.CurrentCulture)], page.FindAll(".list-row .column-value").Select(value => value.TextContent));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "15 Jan 2027", "1h 30m")]
    [InlineData("ar", "15 يناير 2027", "1 س 30 د")]
    public void A_day_and_a_duration_read_whole_in_their_cells(string code, string day, string effort)
    {
        UseLanguage(code);
        TaskRow task = DefaultServerAnswers.LAUNCH_DETAIL.Sections[0].Tasks[0].Showing(new TaskRowFacets([],
            [new TaskRowValue(SHIP_BY, null, null) { Date = new DateOnly(2027, 1, 15) }, new TaskRowValue(EFFORT, null, null) { Seconds = 5400 }]));

        IRenderedComponent<TaskFieldCells> cells = Render<TaskFieldCells>(parameters => parameters.Add(row => row.Task, task)
            .Add(row => row.Fields, [new FieldColumn(SHIP_BY, "Ship by", CustomFieldKind.Date), new FieldColumn(EFFORT, "Effort", CustomFieldKind.Duration)]));

        Assert.Equal([("Ship by", day), ("Effort", effort)], cells.FindAll(".task-cell-field").Select(cell => (cell.QuerySelector(".column-name")!.TextContent, cell.QuerySelector(".column-value")!.TextContent)));
        Assert.Equal([day, effort], cells.FindAll(".column-value").Select(value => value.GetAttribute("title")));
        Assert.Equal([false, true], cells.FindAll(".task-cell-field").Select(cell => cell.ClassList.Contains("is-number")));
        AssertFitsAPhone(cells);
    }

    [Fact]
    public void Unticking_the_tags_hides_them_in_the_list_and_on_the_board()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#display-button").Click();
        page.Find("#show-tags").Click();

        Assert.Contains("fields=none", Navigation.Uri, StringComparison.Ordinal);
        Assert.Empty(page.FindAll(".tag-marks"));

        Navigation.NavigateTo(page.Find("#view-board").GetAttribute("href")!);

        Assert.NotEmpty(page.FindAll(".board-card"));
        Assert.Empty(page.FindAll(".tag-marks"));
    }

    [Fact]
    public void The_board_offers_the_tags_alone()
    {
        UseLanguage("en");
        Navigation.NavigateTo(ProjectLink.BoardPathOf(DefaultServerAnswers.LAUNCH));
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#display-button").Click();

        Assert.Single(page.FindAll("#show-tags"));
        Assert.Empty(page.FindAll("[id^=show-field-]"));
    }

    [Fact]
    public void A_view_opens_with_its_tags_and_fields_and_saves_the_ones_picked()
    {
        UseLanguage("en");
        Server.Answer<ISavedViewService, FoundView>(service => service.GetViewAsync(default!, default),
            new FoundView(new SavedViewSummary(VIEW, "Points", false, new SavedViewSettings { HasTagsHidden = true, FieldIds = [POINTS] })));
        Navigation.NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?named={VIEW}");
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Equal(["Points"], page.FindAll(".task-table-head .task-cell-field").Select(head => head.TextContent.Trim()));
        Assert.Empty(page.FindAll(".tag-marks"));
        Assert.DoesNotContain("has-changes", page.Find("#view-menu-toggle").ClassList);

        page.Find("#display-button").Click();
        page.Find($"#show-field-{PLATFORM}").Click();
        page.Find("#view-menu-toggle").Click();
        page.Find("#save-view").Click();

        SavedViewSettings saved = Assert.Single(Server.Sent<ISavedViewService, ChangeViewForm>(service => service.ChangeViewAsync(default!, default))).Settings;
        Assert.True(saved.HasTagsHidden);
        Assert.Equal([PLATFORM, POINTS], saved.FieldIds);
    }

    [Fact]
    public void A_field_taken_off_the_project_leaves_the_view_unchanged_and_the_address_at_the_next_pick()
    {
        UseLanguage("en");
        Navigation.NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?fields=tags.{GONE}");
        IRenderedComponent<ProjectPage> page = Show();
        Assert.DoesNotContain("has-changes", page.Find("#view-menu-toggle").ClassList);

        page.Find("#display-button").Click();
        page.Find($"#show-field-{POINTS}").Click();

        Assert.EndsWith($"fields=tags.{POINTS}", Navigation.Uri, StringComparison.Ordinal);
        Assert.Contains("has-changes", page.Find("#view-menu-toggle").ClassList);
    }

    private ProjectQuery LastLoad() => Server.Sent<IProjectService, ProjectQuery>(service => service.GetProjectAsync(default!, default))[^1];
}
