using Bunit;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Xunit.Sdk;

namespace Hasana.Server.Client.Tests;

/// <summary>How a date and a range stand in rows, cards and the pane.</summary>
public sealed class WrittenDatesTests : LocalisedContextBase
{
    private static readonly DateOnly START = new(2026, 12, 1);
    private static readonly DateOnly DUE = new(2026, 12, 7);
    private static readonly TaskRow LATE = new(1, "Ink the hero", WorkStatus.ToDo, 0, StartDate: START, DueDate: DUE, IsLate: true);

    public WrittenDatesTests() => Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));

    [Theory]
    [InlineData("en", "1 – 7 Dec", "7 Dec")]
    [InlineData("ar", "1 – 7 ديسمبر", "7 ديسمبر")]
    public void A_late_tasks_range_is_one_isolated_text_with_only_the_due_day_red(string code, string range, string due)
    {
        UseLanguage(code);

        IRenderedComponent<TaskDue> dates = Render<TaskDue>(parameters => parameters.Add(shown => shown.Task, LATE));

        Assert.Equal(range, dates.Find("bdi").TextContent);
        Assert.Equal([due], RedIn(dates));
    }

    [Theory]
    [InlineData("en", "22 Feb 2028 –", "28 Feb 2029")]
    [InlineData("ar", "22 فبراير 2028 –", "28 فبراير 2029")]
    public void A_long_range_in_a_row_breaks_only_between_its_dates_and_its_hint_has_both(string code, string first, string last)
    {
        UseLanguage(code);
        TaskRow task = LATE with { StartDate = new DateOnly(2028, 2, 22), DueDate = new DateOnly(2029, 2, 28), IsLate = false };

        IRenderedComponent<TaskDue> dates = Render<TaskDue>(parameters => parameters.Add(shown => shown.Task, task));

        Assert.Equal([first, last], dates.FindAll("bdi > span").Select(date => date.TextContent));
        Assert.Equal($"{first} {last}", dates.Find("bdi").TextContent);
        Assert.Empty(dates.FindAll(".truncate"));
        Assert.Equal(2, dates.Find(".task-due").GetAttribute("title")!.Split('\n').Length);
    }

    [Theory]
    [InlineData("en", "Starts 22 Feb 2028", "22 Feb 2028")]
    [InlineData("ar", "يبدأ 22 فبراير 2028", "22 فبراير 2028")]
    public void A_project_with_only_a_start_keeps_its_date_in_one_piece(string code, string words, string date)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectDatesText> dates = Render<ProjectDatesText>(parameters => parameters.Add(shown => shown.Range, new DateRange(new DateOnly(2028, 2, 22), null)));

        Assert.Equal(words, dates.Find("span").TextContent);
        Assert.Equal(date, dates.Find(".written-dates > span").TextContent);
    }

    [Theory]
    [InlineData("en", "22 Feb 2028 –", "28 Feb 2029")]
    [InlineData("ar", "22 فبراير 2028 –", "28 فبراير 2029")]
    public void A_projects_long_range_in_a_table_breaks_only_between_its_dates(string code, string first, string last)
    {
        UseLanguage(code);
        ProjectSummary project = new(1, "Spring release", ProjectKind.Delivery, ItemVisibility.Public, DefaultServerAnswers.CHARACTERS, "Characters")
        {
            StartDate = new DateOnly(2028, 2, 22),
            TargetFinish = new DateOnly(2029, 2, 28),
        };

        IRenderedComponent<ProjectWhen> when = Render<ProjectWhen>(parameters => parameters.Add(shown => shown.Project, project));

        Assert.Equal([first, last], when.FindAll(".project-dates-shown > .written-dates > span").Select(date => date.TextContent));
        Assert.Empty(when.FindAll(".truncate"));
    }

    [Fact]
    public void A_range_of_one_day_is_one_date()
    {
        IRenderedComponent<TaskDue> dates = Render<TaskDue>(parameters => parameters.Add(shown => shown.Task, LATE with { StartDate = DUE, IsLate = false }));

        Assert.Equal("Yesterday", dates.Find("bdi").TextContent);
        Assert.Empty(RedIn(dates));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_pane_shows_only_the_late_day_red_to_whoever_may_change_it_or_not(bool canEdit)
    {
        IRenderedComponent<DateField> field = Render<DateField>(parameters => parameters
            .Add(shown => shown.Id, "due")
            .Add(shown => shown.Label, "Due date")
            .Add(shown => shown.CanEdit, canEdit)
            .Add(shown => shown.Start, START)
            .Add(shown => shown.Value, DUE)
            .Add(shown => shown.IsLate, true));

        Assert.Equal("1 – 7 Dec", field.Find("#due").TextContent.Trim());
        Assert.Equal(["7 Dec"], RedIn(field));
        Assert.Equal(canEdit ? "BUTTON" : "SPAN", field.Find("#due").TagName);
    }

    [Theory]
    [InlineData(true, "1 – 7 Dec", "7 Dec")]
    [InlineData(false, "Target finish Yesterday", "Yesterday")]
    public void A_late_projects_dates_show_what_has_passed_red(bool hasStart, string words, string red)
    {
        ProjectSummary project = new(1, "Spring release", ProjectKind.Delivery, ItemVisibility.Public, DefaultServerAnswers.CHARACTERS, "Characters") { StartDate = hasStart ? START : null, TargetFinish = DUE, IsLate = true };

        IRenderedComponent<ProjectWhen> when = Render<ProjectWhen>(parameters => parameters.Add(shown => shown.Project, project));

        Assert.StartsWith(words, when.Find(".project-dates-shown").TextContent.Trim());
        Assert.Equal([red], RedIn(when));
    }

    [Theory]
    [InlineData("24/12/2026", true)]
    [InlineData("24\u200f/12\u200f/2026", true)]
    [InlineData("2026-12-24", true)]
    [InlineData("24/12", true)]
    [InlineData("12/24", true)]
    [InlineData("24\u200f/12", true)]
    [InlineData("24 Dec 2026", false)]
    [InlineData("24.12.2026", true)]
    [InlineData("24/12/26", true)]
    [InlineData("1.2.3", false)]
    [InlineData("1.2.3.4", false)]
    [InlineData("15/12.5", false)]
    [InlineData("3/4", false)]
    public void A_date_in_numbers_on_a_screen_is_found(string words, bool isFound)
    {
        IRenderedComponent<IComponent> text = RenderDetached(builder => builder.AddContent(0, words));
        IRenderedComponent<IComponent> hover = RenderDetached(builder =>
        {
            builder.OpenElement(0, "p");
            builder.AddAttribute(1, "title", words);
            builder.CloseElement();
        });

        Assert.Equal(isFound, NumericDatesIn(text).Any());
        Assert.Equal(isFound, NumericDatesIn(hover).Any());
    }

    [Fact]
    public async Task A_test_whose_screen_ends_with_a_date_in_numbers_fails_as_xunit_disposes_it()
    {
        NumericScreen test = new();
        test.Render<NumericDate>();

        await Assert.ThrowsAsync<EmptyException>(() => ((IAsyncDisposable)test).DisposeAsync().AsTask());
    }

    /// <summary>Renders <paramref name="content" /> without the check every screen of a test goes through.</summary>
    private IRenderedComponent<IComponent> RenderDetached(RenderFragment content) => Render(content);

    private static IEnumerable<string> RedIn<TComponent>(IRenderedComponent<TComponent> screen) where TComponent : IComponent =>
        screen.FindAll(".text-error").Select(element => element.TextContent.Trim());

    private sealed class NumericDate : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, "24/12/2026");
    }

    /// <summary>Stands for a test that renders a screen.</summary>
    private sealed class NumericScreen : LocalisedContextBase;
}
