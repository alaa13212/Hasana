using System.Globalization;
using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class PortfolioColumnScreenTests : LocalisedContextBase
{
    private const long NOTE = 1;
    private const long BUDGET = 2;
    private const long RISK = 3;
    private const long LAUNCH_ITEM = 100 + DefaultServerAnswers.LAUNCH;
    private const long NESTED = 70;
    private const long NESTED_ITEM = 9;

    private static readonly IReadOnlyList<PortfolioFieldSummary> FIELDS =
    [
        new(NOTE, "ملاحظة", CustomFieldKind.Text, []),
        new(BUDGET, "Budget", CustomFieldKind.Number, []),
        new(RISK, "Risk", CustomFieldKind.Dropdown, [new CustomFieldOptionSummary(11, "Low"), new CustomFieldOptionSummary(12, "High")]),
    ];

    private readonly StubBrowserDragging _dragging = new();

    public PortfolioColumnScreenTests()
    {
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
    }

    [Theory]
    [InlineData("en", "Name,Summary,Owning team,Project owner,Milestones,Late tasks,Last status update", "1 of 3")]
    [InlineData("ar", "الاسم,الملخص,الفريق المالك,مالك المشروع,المعالم,المهام المتأخرة,آخر تحديث للحالة", "1 من 3")]
    public void The_table_shows_the_default_columns_after_the_name_and_summary(string code, string heads, string milestones)
    {
        UseLanguage(code);

        IRenderedComponent<PortfolioPage> page = Show();

        Assert.Equal(heads.Split(','), page.FindAll("#portfolio-table thead th").Select(head => head.TextContent));
        Assert.Contains("portfolio-name", page.Find("#portfolio-table thead th:first-child").ClassList);
        Assert.Equal("الشخصيات", Cell(page, PortfolioColumn.OwningTeam).QuerySelector("bdi")!.TextContent);
        Assert.Equal(DefaultServerAnswers.SAAD.Name, Cell(page, PortfolioColumn.ProjectOwner).QuerySelector("bdi")!.TextContent);
        Assert.Equal(milestones, Cell(page, PortfolioColumn.MilestoneProgress).TextContent.Trim());
        AngleSharp.Dom.IElement late = Cell(page, PortfolioColumn.LateTasks).QuerySelector("a")!;
        Assert.Equal(("2", true), (late.TextContent, late.ClassList.Contains("text-error")));
        Assert.Contains(FilterField.Late.ToString(), late.GetAttribute("href"), StringComparison.Ordinal);
        Assert.StartsWith("2026-07-01", Cell(page, PortfolioColumn.LastStatusUpdate).QuerySelector("time")!.GetAttribute("datetime"), StringComparison.Ordinal);
        Assert.Equal(["Art", "", "", "0", ""], page.FindAll($"#portfolio-project-{DefaultServerAnswers.IDEAS} td[data-column]").Select(cell => cell.TextContent.Trim()));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Start date", "Next milestone", "Waiting in Intake", "Waiting in Intake: 4 tasks")]
    [InlineData("ar", "تاريخ البدء", "المعلم التالي", "بانتظار طلبات الفريق", "بانتظار طلبات الفريق: 4 مهمة")]
    public void The_optional_columns_show_the_start_date_the_next_milestone_and_the_tasks_in_Intake(string code, string start, string next, string intake, string count)
    {
        UseLanguage(code);
        Answer(DefaultServerAnswers.ROADMAP_DETAIL with { Columns = [PortfolioColumn.StartDate, PortfolioColumn.NextMilestone, PortfolioColumn.WaitingInIntake] });

        IRenderedComponent<PortfolioPage> page = Show();

        Assert.Equal([start, next, intake], page.FindAll("#portfolio-table thead th[data-column]").Select(head => head.TextContent));
        Assert.Contains("2026", Cell(page, PortfolioColumn.StartDate).TextContent, StringComparison.Ordinal);
        AngleSharp.Dom.IElement milestone = Cell(page, PortfolioColumn.NextMilestone).QuerySelector("a")!;
        Assert.Equal(("Beta", ProjectLink.OverviewTaskPathOf(DefaultServerAnswers.LAUNCH, 41)), (milestone.TextContent, milestone.GetAttribute("href")));
        AngleSharp.Dom.IElement waiting = Cell(page, PortfolioColumn.WaitingInIntake).QuerySelector("a")!;
        Assert.Equal(("4", count), (waiting.TextContent, waiting.GetAttribute("aria-label")));
        Assert.Contains(FilterField.Intake.ToString(), waiting.GetAttribute("href"), StringComparison.Ordinal);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Columns", "Late tasks")]
    [InlineData("ar", "الأعمدة", "المهام المتأخرة")]
    public void An_editor_shows_and_hides_columns_from_the_menu(string code, string menu, string late)
    {
        UseLanguage(code);
        IRenderedComponent<PortfolioPage> page = Show();

        Assert.Equal(menu, page.Find("#portfolio-columns").TextContent.Trim());
        page.Find("#portfolio-columns").Click();
        Assert.Contains(page.FindAll("#portfolio-columns-panel label"), label => label.TextContent.Trim() == late);
        Assert.True(page.Find("#portfolio-column-LateTasks").HasAttribute("checked"));
        Assert.False(page.Find("#portfolio-column-StartDate").HasAttribute("checked"));
        page.Find("#portfolio-column-StartDate").Change(true);
        page.Find("#portfolio-column-LateTasks").Change(false);

        Assert.Equal([(DefaultServerAnswers.ROADMAP, PortfolioColumn.StartDate, true), (DefaultServerAnswers.ROADMAP, PortfolioColumn.LateTasks, false)],
            Server.Sent<IPortfolioService, PortfolioColumnForm>(service => service.ShowColumnAsync(default!, default)).Select(form => (form.PortfolioId, form.Column, form.IsShown)));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Budget for Launch", "None")]
    [InlineData("ar", "Budget في Launch", "بلا")]
    public void An_editor_sets_a_value_of_each_kind_in_place_on_a_project_and_a_nested_portfolio(string code, string label, string none)
    {
        UseLanguage(code);
        AnswerFields(canEdit: true);
        IRenderedComponent<PortfolioPage> page = Show();

        Assert.Equal(["ملاحظة", "Budget", "Risk"], page.FindAll("#portfolio-table thead th[data-field] bdi").Select(head => head.TextContent));
        Assert.Equal(("12.5", label), (page.Find(ValueOf(LAUNCH_ITEM, BUDGET)).GetAttribute("value"), page.Find(ValueOf(LAUNCH_ITEM, BUDGET)).GetAttribute("aria-label")));
        Assert.Equal([none, "Low", "High"], page.FindAll($"{ValueOf(LAUNCH_ITEM, RISK)} option").Select(option => option.TextContent));
        page.Find(ValueOf(LAUNCH_ITEM, NOTE)).Change("Board asked");
        page.Find(ValueOf(LAUNCH_ITEM, BUDGET)).Change("7.25");
        page.Find(ValueOf(LAUNCH_ITEM, BUDGET)).Change("");
        page.Find(ValueOf(LAUNCH_ITEM, RISK)).Change("1");
        page.Find(ValueOf(NESTED_ITEM, RISK)).Change("0");

        Assert.Equal(
            [
                (LAUNCH_ITEM, NOTE, "Board asked", null, null), (LAUNCH_ITEM, BUDGET, "", 7.25m, null), (LAUNCH_ITEM, BUDGET, "", null, null), (LAUNCH_ITEM, RISK, "", null, 11L),
                (NESTED_ITEM, RISK, "", (decimal?)null, (long?)null),
            ],
            Server.Sent<IPortfolioFieldService, PortfolioFieldValueForm>(service => service.SetValueAsync(default!, default))
                .Select(form => (form.ItemId, form.FieldId, form.Text, form.Number, form.OptionId)));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void A_reader_reads_the_values_and_gets_no_column_menu_new_field_or_controls(string code)
    {
        UseLanguage(code);
        AnswerFields(canEdit: false);

        IRenderedComponent<PortfolioPage> page = Show();

        Assert.Equal(["", 12.5m.ToString(CultureInfo.CurrentCulture), "High"],
            page.FindAll($"#portfolio-project-{DefaultServerAnswers.LAUNCH} td[data-field]").Select(cell => cell.TextContent.Trim()));
        Assert.Empty(page.FindAll("#portfolio-columns, #new-field-open, [id^=portfolio-value-]"));
    }

    [Theory]
    [InlineData("en", "This portfolio no longer lists this item, or you can't see it. Reload the page.")]
    [InlineData("ar", "لم تعد المحفظة تدرج هذا العنصر، أو لا يمكنك رؤيته. أعد تحميل الصفحة.")]
    public void A_refused_value_says_why(string code, string why)
    {
        UseLanguage(code);
        AnswerFields(canEdit: true);
        Server.Refuse<IPortfolioFieldService>(service => service.SetValueAsync(default!, default), Refusal.PortfolioItemNotListed);
        IRenderedComponent<PortfolioPage> page = Show();

        page.Find(ValueOf(LAUNCH_ITEM, NOTE)).Change("Board asked");

        Assert.Contains(why, page.Find("[role=alert]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Items_opened_in_place_follow_the_columns_of_the_table_and_show_no_values_of_their_own_portfolios_fields()
    {
        UseLanguage("en");
        PortfolioDetail top = AnswerFields(canEdit: true);
        PortfolioDetail inside = top with { Id = NESTED, Portfolios = [], Fields = [], Columns = [], Projects = [top.Projects[0] with { ItemId = 300, ProjectId = 30 }] };
        Server.Answer<IPortfolioService, long, PortfolioDetail>(service => service.GetPortfolioAsync(0, default), id => id == NESTED ? inside : top);
        IRenderedComponent<PortfolioPage> page = Show();

        page.Find($"#portfolio-open-{NESTED}").Click();

        int heads = page.FindAll("#portfolio-table thead th").Count;
        Assert.Equal(heads, page.FindAll($"#nested-{NESTED}-project-30 > *").Count);
        Assert.All(page.FindAll($"#nested-{NESTED}-project-30 td[data-field]"), cell => Assert.Empty(cell.TextContent.Trim()));
        Assert.Empty(page.FindAll("[id^=portfolio-value-300-]"));
    }

    [Theory]
    [InlineData("en", "New Portfolio field")]
    [InlineData("ar", "حقل محفظة جديد")]
    public void An_editor_creates_a_Dropdown_field_from_the_portfolios_page(string code, string create)
    {
        UseLanguage(code);
        IRenderedComponent<PortfolioPage> page = Show();

        Assert.Equal(create, page.Find("#new-field-open").TextContent.Trim());
        page.Find("#new-field-name").Change("Risk");
        page.Find("#new-field-kind").Change(((int)CustomFieldKind.Dropdown).ToString(CultureInfo.InvariantCulture));
        page.Find("#new-field-options-add").Click();
        page.Find("#new-field-options-0").Change("Low");
        page.Find("#new-field-form").Submit();

        NewPortfolioFieldForm sent = Assert.Single(Server.Sent<IPortfolioFieldService, NewPortfolioFieldForm>(service => service.CreateFieldAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.ROADMAP, "Risk", CustomFieldKind.Dropdown), (sent.PortfolioId, sent.Name, sent.Kind));
        Assert.Equal(["Low"], sent.OptionNames);
    }

    [Theory]
    [InlineData("en", "Portfolio fields", "Delete field", "The field Budget and every value it has in this portfolio are deleted for good.")]
    [InlineData("ar", "حقول المحفظة", "حذف الحقل", "يُحذف الحقل Budget وكل قيمه في هذه المحفظة نهائيًا.")]
    public void Settings_rename_move_and_delete_the_fields(string code, string heading, string delete, string intro)
    {
        UseLanguage(code);
        AnswerFields(canEdit: true);
        IRenderedComponent<PortfolioSettingsPage> page = ShowSettings();

        Assert.Equal(heading, page.Find("#portfolio-fields-section h2").TextContent);
        page.Find($"#edit-field-{BUDGET}-name").Change("Cost");
        page.Find($"#edit-field-{BUDGET}-form").Submit();
        page.Find($"#field-handle-{BUDGET}").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
        Assert.Equal(delete, page.Find($"#delete-field-{BUDGET}").TextContent);
        Assert.Equal(intro, page.Find($"#delete-field-{BUDGET}-dialog p").TextContent.Replace("\u2068", "").Replace("\u2069", ""));
        page.Find($"#delete-field-{BUDGET}-confirm").Click();

        EditPortfolioFieldForm edited = Assert.Single(Server.Sent<IPortfolioFieldService, EditPortfolioFieldForm>(service => service.EditFieldAsync(default!, default)));
        Assert.Equal((BUDGET, "Cost"), (edited.FieldId, edited.Name));
        MovePortfolioFieldForm moved = Assert.Single(Server.Sent<IPortfolioFieldService, MovePortfolioFieldForm>(service => service.MoveFieldAsync(default!, default)));
        Assert.Equal((BUDGET, -1), (moved.FieldId, moved.Places));
        Assert.Equal([BUDGET], Server.Sent<IPortfolioFieldService, long>(service => service.DeleteFieldAsync(0, default)));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "This portfolio has no fields.")]
    [InlineData("ar", "لا حقول لهذه المحفظة.")]
    public void Settings_list_the_fields_to_a_reader_without_controls_and_say_when_there_are_none(string code, string none)
    {
        UseLanguage(code);
        Answer(DefaultServerAnswers.ROADMAP_DETAIL);
        Assert.Contains(none, ShowSettings().Find("#portfolio-fields-section").TextContent, StringComparison.Ordinal);
        AnswerFields(canEdit: false);

        IRenderedComponent<PortfolioSettingsPage> page = ShowSettings();

        Assert.Equal(3, page.FindAll("#portfolio-fields li").Count);
        Assert.NotEmpty(page.FindAll("#portfolio-fields-note"));
        Assert.Empty(page.FindAll("#new-field-open, [id^=field-handle-], [id^=edit-field-], [id^=delete-field-]"));
    }

    private static string ValueOf(long itemId, long fieldId) => $"#portfolio-value-{itemId}-{fieldId}";

    private static AngleSharp.Dom.IElement Cell(IRenderedComponent<PortfolioPage> page, PortfolioColumn column) =>
        page.Find($"#portfolio-project-{DefaultServerAnswers.LAUNCH} td[data-column={column}]");

    /// <summary>Answers a portfolio with a Text, a Number and a Dropdown field, of which Launch has a number and an option, and a nested portfolio that has none.</summary>
    private PortfolioDetail AnswerFields(bool canEdit)
    {
        PortfolioDetail portfolio = DefaultServerAnswers.ROADMAP_DETAIL;
        PortfolioProjectRow launch = portfolio.Projects[0] with { Values = [new PortfolioFieldAnswer(BUDGET, null, 12.5m, null), new PortfolioFieldAnswer(RISK, null, null, 12)] };
        NestedPortfolioRow nested = new(NESTED_ITEM, NESTED, "Launches", ItemVisibility.Public, "Art", new PortfolioRollup(0, 0, 0, null), []);
        PortfolioDetail answered = portfolio with { CanEdit = canEdit, Fields = FIELDS, Portfolios = [nested], Projects = [launch, portfolio.Projects[1]] };
        Answer(answered);
        return answered;
    }

    private void Answer(PortfolioDetail detail) => Server.Answer<IPortfolioService, PortfolioDetail>(service => service.GetPortfolioAsync(0, default), detail);

    private IRenderedComponent<PortfolioPage> Show() => Render<PortfolioPage>(parameters => parameters.Add(page => page.PortfolioId, DefaultServerAnswers.ROADMAP));

    private IRenderedComponent<PortfolioSettingsPage> ShowSettings() =>
        Render<PortfolioSettingsPage>(parameters => parameters.Add(page => page.PortfolioId, DefaultServerAnswers.ROADMAP));
}
