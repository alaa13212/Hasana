using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Setup;
using Hasana.Domain.Calendar;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class DatePickerTests : LocalisedContextBase
{
    private const string KEYBOARD_MODULE = "./js/keyboard.js";

    private static readonly DateOnly WEDNESDAY = new(2026, 12, 9);

    private readonly WorkingCalendar _calendar = new(
        new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"),
        new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));

    [Theory]
    [InlineData("en", "December 2026")]
    [InlineData("ar", "ديسمبر 2026")]
    public void The_picker_shades_the_non_working_days_of_its_month(string code, string month)
    {
        UseLanguage(code);
        IRenderedComponent<DatePicker> picker = RenderPicker(WEDNESDAY);

        picker.Find("#due-date").Click();

        Assert.Equal(month, picker.Find("[aria-live]").TextContent);
        Assert.Equal(Enumerable.Range(1, 31).Select(day => day.ToString()), Days(picker).Select(day => day.TextContent));
        Assert.Equal(
            [4, 5, 11, 12, 18, 19, 25, 26],
            Days(picker).Where(day => day.ParentElement!.ClassList.Contains("non-working-day")).Select(day => int.Parse(day.TextContent)));
    }

    [Theory]
    [InlineData("en", "Friday")]
    [InlineData("ar", "الجمعة")]
    public void A_non_working_day_can_still_be_picked(string code, string shown)
    {
        UseLanguage(code);
        DateOnly? picked = null;
        IRenderedComponent<DatePicker> picker = RenderPicker(WEDNESDAY, day => picked = day);
        picker.Find("#due-date").Click();

        picker.Find("[data-date='2026-12-11']").Click();

        Assert.Equal(new DateOnly(2026, 12, 11), picked);
        Assert.Empty(Days(picker));
        Assert.Equal(shown, picker.Find("#due-date").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", 0, "Today", 8)]
    [InlineData("en", 1, "Tomorrow", 9)]
    [InlineData("en", 2, "Next week", 13)]
    [InlineData("ar", 0, "اليوم", 8)]
    [InlineData("ar", 1, "غدًا", 9)]
    [InlineData("ar", 2, "الأسبوع التالي", 13)]
    public void A_shortcut_picks_a_near_day_in_one_press(string code, int place, string words, int day)
    {
        UseLanguage(code);
        DateOnly? picked = null;
        IRenderedComponent<DatePicker> picker = Render<DatePicker>(parameters => parameters
            .Add(shown => shown.Id, "due-date")
            .Add(shown => shown.Label, "Due")
            .Add(shown => shown.Calendar, _calendar)
            .Add(shown => shown.HasShortcuts, true)
            .Add(shown => shown.ValueChanged, date => picked = date));
        picker.Find("#due-date").Click();
        IElement shortcut = picker.FindAll(".date-shortcuts button")[place];

        Assert.Equal(words, shortcut.TextContent);
        shortcut.Click();

        Assert.Equal(new DateOnly(2026, 12, day), picked);
        Assert.Empty(picker.FindAll(".date-shortcuts"));
    }

    [Theory]
    [InlineData("en", "ArrowRight")]
    [InlineData("ar", "ArrowLeft")]
    public void Arrow_keys_move_to_the_next_day_in_the_reading_direction(string code, string nextDayKey)
    {
        UseLanguage(code);
        IRenderedComponent<DatePicker> picker = RenderPicker(WEDNESDAY);
        picker.Find("#due-date").Click();

        FocusedDay(picker).KeyDown(nextDayKey);

        Assert.Equal("2026-12-10", FocusedDay(picker).GetAttribute("data-date"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Moving_down_past_the_end_of_the_month_shows_the_next_month(string code)
    {
        UseLanguage(code);
        IRenderedComponent<DatePicker> picker = RenderPicker(new DateOnly(2026, 12, 30));
        picker.Find("#due-date").Click();

        FocusedDay(picker).KeyDown("ArrowDown");

        Assert.Equal("2027-01-06", FocusedDay(picker).GetAttribute("data-date"));
        Assert.Equal(31, Days(picker).Count());
    }

    [Theory]
    [InlineData("PageDown", "2027-01-09")]
    [InlineData("PageUp", "2026-11-09")]
    public void Turning_the_page_puts_the_focus_on_the_day_it_moves_to(string key, string day)
    {
        IRenderedComponent<DatePicker> picker = RenderPicker(WEDNESDAY);
        picker.Find("#due-date").Click();
        List<string?> shownBefore = Days(picker).Select(shown => shown.GetAttribute("blazor:elementReference")).ToList();

        FocusedDay(picker).KeyDown(key);

        JSRuntimeInvocation focused = JSInterop.VerifyFocusAsyncInvoke();
        Assert.Equal(day, FocusedDay(picker).GetAttribute("data-date"));
        Assert.DoesNotContain(Assert.IsType<ElementReference>(focused.Arguments[0]).Id, shownBefore);
    }

    [Fact]
    public void Escape_closes_the_picker_without_picking()
    {
        bool hasPicked = false;
        IRenderedComponent<DatePicker> picker = RenderPicker(WEDNESDAY, _ => hasPicked = true);
        picker.Find("#due-date").Click();

        FocusedDay(picker).KeyDown("Escape");

        Assert.Empty(Days(picker));
        Assert.False(hasPicked);
    }

    [Fact]
    public void Escape_closes_the_picker_from_a_month_button()
    {
        IRenderedComponent<DatePicker> picker = RenderPicker(WEDNESDAY);
        picker.Find("#due-date").Click();

        picker.FindAll("[role=dialog] button[aria-label]")[0].KeyDown("Escape");

        Assert.Empty(Days(picker));
    }

    [Fact]
    public void The_open_picker_keeps_its_keys_from_scrolling_the_page_and_from_pressing_the_button_it_goes_back_to()
    {
        BunitJSModuleInterop keyboard = JSInterop.SetupModule(KEYBOARD_MODULE);
        IRenderedComponent<DatePicker> picker = RenderPicker(WEDNESDAY);

        picker.Find("#due-date").Click();

        Assert.Equal(["ArrowDown", "ArrowLeft", "ArrowRight", "ArrowUp", "End", "Enter", "Home", "PageDown", "PageUp"], KeptFrom(picker.Find("table")));
        Assert.Equal(["ArrowDown", "Enter"], KeptFrom(picker.Find("#due-date-end")));

        IEnumerable<string> KeptFrom(IElement element) => keyboard.Invocations["preventKeyDefaults"]
            .Where(call => Assert.IsType<ElementReference>(call.Arguments[0]).Id == element.GetAttribute("blazor:elementReference"))
            .SelectMany(call => Assert.IsAssignableFrom<IEnumerable<string>>(call.Arguments[1]))
            .Order();
    }

    [Fact]
    public void Closing_the_picker_lets_its_keys_scroll_the_page_again()
    {
        BunitJSModuleInterop keyboard = JSInterop.SetupModule(KEYBOARD_MODULE);
        IRenderedComponent<DatePicker> picker = RenderPicker(WEDNESDAY);
        picker.Find("#due-date").Click();

        FocusedDay(picker).KeyDown("Escape");

        keyboard.VerifyInvoke("remove", keyboard.Invocations["preventKeyDefaults"].Count);
    }

    [Fact]
    public async Task Removing_the_open_picker_lets_its_keys_scroll_the_page_again()
    {
        BunitJSModuleInterop keyboard = JSInterop.SetupModule(KEYBOARD_MODULE);
        IRenderedComponent<DatePicker> picker = RenderPicker(WEDNESDAY);
        picker.Find("#due-date").Click();

        await DisposeComponentsAsync();

        keyboard.VerifyInvoke("remove", keyboard.Invocations["preventKeyDefaults"].Count);
    }

    [Theory]
    [InlineData("en", "Home", "2026-12-06")]
    [InlineData("en", "End", "2026-12-12")]
    [InlineData("ar", "Home", "2026-12-06")]
    [InlineData("ar", "End", "2026-12-12")]
    public void Home_and_End_move_to_the_ends_of_the_organisations_week_whatever_the_language(string code, string key, string day)
    {
        UseLanguage(code);
        IRenderedComponent<DatePicker> picker = RenderPicker(WEDNESDAY);
        picker.Find("#due-date").Click();

        FocusedDay(picker).KeyDown(key);

        Assert.Equal(day, FocusedDay(picker).GetAttribute("data-date"));
    }

    [Fact]
    public void A_picked_non_working_day_stays_shaded()
    {
        IRenderedComponent<DatePicker> picker = RenderPicker(new DateOnly(2026, 12, 11));

        picker.Find("#due-date").Click();

        IElement picked = picker.Find("[data-date='2026-12-11']");
        Assert.Contains("btn-primary", picked.ClassList);
        Assert.Contains("non-working-day", picked.ParentElement!.ClassList);
        Assert.DoesNotContain("non-working-day", picker.Find("[data-date='2026-12-10']").ParentElement!.ClassList);
    }

    [Theory]
    [InlineData("en", "Pick a date")]
    [InlineData("ar", "اختر تاريخًا")]
    public void With_no_date_yet_the_picker_opens_on_today_in_the_organisation_time_zone(string code, string prompt)
    {
        UseLanguage(code);
        IRenderedComponent<DatePicker> picker = RenderPicker(null);
        string shownBeforeOpening = picker.Find("#due-date").TextContent.Trim();

        picker.Find("#due-date").Click();

        Assert.Equal(prompt, shownBeforeOpening);
        Assert.Equal("2026-12-08", FocusedDay(picker).GetAttribute("data-date"));
        Assert.Equal("2026-12-08", picker.Find("[aria-current=date]").GetAttribute("data-date"));
    }

    [Theory]
    [InlineData("en", "January 2027")]
    [InlineData("ar", "يناير 2027")]
    public void The_next_month_button_turns_the_page(string code, string month)
    {
        UseLanguage(code);
        IRenderedComponent<DatePicker> picker = RenderPicker(WEDNESDAY);
        picker.Find("#due-date").Click();

        picker.FindAll("[role=dialog] button[aria-label]")[1].Click();

        Assert.Equal(month, picker.Find("[aria-live]").TextContent);
        Assert.Equal(31, Days(picker).Count());
    }

    [Theory]
    [InlineData("en", "1 January 2027")]
    [InlineData("ar", "1 يناير 2027")]
    public void The_days_of_the_months_beside_it_fill_six_weeks_and_can_be_picked(string code, string name)
    {
        UseLanguage(code);
        DateOnly? picked = null;
        IRenderedComponent<DatePicker> picker = RenderPicker(WEDNESDAY, day => picked = day);
        picker.Find("#due-date").Click();
        IReadOnlyList<IElement> days = picker.FindAll("[data-date]");
        IElement newYear = picker.Find("[data-date='2027-01-01']");

        Assert.Equal(["2026-11-29", "2027-01-09"], [days[0].GetAttribute("data-date"), days[^1].GetAttribute("data-date")]);
        Assert.Contains("outside-day", newYear.ClassList);
        Assert.Equal(name, newYear.GetAttribute("aria-label"));
        Assert.DoesNotContain("2026", days[0].GetAttribute("aria-label")!);
        newYear.Click();

        Assert.Equal(new DateOnly(2027, 1, 1), picked);
    }

    [Fact]
    public void A_range_is_one_band_from_its_start_to_its_end()
    {
        IRenderedComponent<DatePicker> picker = Render<DatePicker>(parameters => parameters
            .Add(component => component.Id, "due-date")
            .Add(component => component.Label, "Due date")
            .Add(component => component.Calendar, _calendar)
            .Add(component => component.HasStart, true)
            .Add(component => component.Start, WEDNESDAY.AddDays(-2))
            .Add(component => component.Value, WEDNESDAY));

        picker.Find("#due-date").Click();

        Assert.Equal("2026-12-07", picker.Find(".range-start > button").GetAttribute("data-date"));
        Assert.Equal("2026-12-08", Assert.Single(picker.FindAll(".date-between > button")).GetAttribute("data-date"));
        Assert.Equal("2026-12-09", picker.Find(".range-end > button").GetAttribute("data-date"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_open_picker_fits_a_phone(string code)
    {
        UseLanguage(code);
        IRenderedComponent<DatePicker> picker = RenderPicker(WEDNESDAY);

        picker.Find("#due-date").Click();

        AssertFitsAPhone(picker);
    }

    [Fact]
    public void The_picker_takes_the_focus_only_once_it_stands_on_the_side_with_room()
    {
        TaskCompletionSource placing = new();
        StubBrowserElements elements = new() { MenuPlaced = placing.Task };
        Services.AddSingleton<IBrowserElements>(elements);
        IRenderedComponent<DatePicker> picker = RenderPicker(WEDNESDAY);

        picker.Find("#due-date").Click();

        picker.WaitForAssertion(() => Assert.Single(elements.Shown));
        Assert.Empty(elements.Written);
        placing.SetResult();
        picker.WaitForAssertion(() => Assert.Equal(["due-date-end"], elements.Written));
    }

    [Theory]
    [InlineData("en", "9 dec", "Pick today or an earlier day.")]
    [InlineData("ar", "9 ديسمبر", "اختر اليوم أو يومًا قبله.")]
    public void A_picker_up_to_today_takes_no_later_day(string code, string tomorrow, string refused)
    {
        UseLanguage(code);
        DateOnly? picked = null;
        IRenderedComponent<DatePicker> picker = Render<DatePicker>(parameters => parameters
            .Add(shown => shown.Id, "due-date")
            .Add(shown => shown.Label, "Date")
            .Add(shown => shown.Calendar, _calendar)
            .Add(shown => shown.IsUpToToday, true)
            .Add(shown => shown.ValueChanged, date => picked = date));
        picker.Find("#due-date").Click();

        Assert.False(picker.Find("[data-date='2026-12-08']").HasAttribute("disabled"));
        Assert.True(picker.Find("[data-date='2026-12-09']").HasAttribute("disabled"));
        picker.Find("#due-date-end").Input(tomorrow);
        Assert.Contains(refused, picker.Find("#due-date-saying").TextContent);
        picker.Find("#due-date-end").KeyDown("Enter");
        Assert.Null(picked);

        picker.Find("[data-date='2026-12-07']").Click();
        Assert.Equal(new DateOnly(2026, 12, 7), picked);
    }

    private static IElement FocusedDay(IRenderedComponent<DatePicker> picker) => picker.Find("[data-date][tabindex='0']");

    private IRenderedComponent<DatePicker> RenderPicker(DateOnly? value, Action<DateOnly?>? picked = null) =>
        Render<DatePicker>(parameters => parameters
            .Add(component => component.Id, "due-date")
            .Add(component => component.Label, "Due date")
            .Add(component => component.Calendar, _calendar)
            .Add(component => component.Value, value)
            .Add(component => component.ValueChanged, day => picked?.Invoke(day)));

    private static IEnumerable<IElement> Days(IRenderedComponent<DatePicker> picker) => picker.FindAll("[data-date]:not(.outside-day)");
}
