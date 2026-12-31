using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Tasks;
using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>The picker of a Due date with its Start date, seen on Wednesday 23 December 2026.</summary>
public sealed class DateRangePickerTests : LocalisedContextBase
{
    private static readonly DateOnly START = new(2026, 12, 20);
    private static readonly DateOnly DUE = new(2026, 12, 28);
    private static readonly DateOnly REQUESTED = new(2026, 12, 29);

    private readonly StubBrowserElements _elements = new();
    private readonly List<DateRange> _saved = [];
    private IRenderedComponent<DatePicker>? _open;

    private readonly WorkingCalendar _calendar = new(
        new CalendarSettings([DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday], "Asia/Riyadh"),
        new FakeTimeProvider(new DateTimeOffset(2026, 12, 23, 9, 0, 0, TimeSpan.Zero)));

    public DateRangePickerTests() => Services.AddSingleton<IBrowserElements>(_elements);

    [Theory]
    [InlineData("en", "+ Start date", "Start date", "Sun 20 Dec – Mon 28 Dec, 7 working days")]
    [InlineData("ar", "+ تاريخ البدء", "تاريخ البدء", "الأحد 20 ديسمبر – الاثنين 28 ديسمبر، 7 أيام عمل")]
    public void A_start_date_gets_its_box_on_demand_and_both_are_saved_once_the_picker_closes(string code, string add, string label, string taking)
    {
        UseLanguage(code);
        IRenderedComponent<DatePicker> picker = Open(new DateRange(null, DUE));

        Assert.Equal(add, picker.Find("#due-start-add").TextContent);
        picker.Find("#due-start-add").Click();
        Assert.Equal(label, picker.Find("label[for=due-start]").TextContent);
        Pick(picker, START);

        Assert.Equal(taking, SayingOf(picker));
        AssertFitsAPhone(picker);
        Assert.Empty(_saved);
        picker.Find("#due-done").Click();
        Assert.Equal([new DateRange(START, DUE)], _saved);
        Assert.Empty(picker.FindAll("[role=dialog]"));
    }

    [Fact]
    public void Enter_or_a_click_outside_saves_a_range_and_Escape_changes_nothing()
    {
        IRenderedComponent<DatePicker> picker = Open(new DateRange(START, DUE));
        Pick(picker, REQUESTED);
        picker.Find("[data-date='2026-12-29']").KeyDown("Escape");
        Assert.Empty(_saved);

        picker.Find("#due").Click();
        Pick(picker, REQUESTED);
        picker.Find("#due-end").KeyDown("Enter");
        picker.Find("#due").Click();
        picker.Find("#due-start").Focus();
        Pick(picker, DUE);
        picker.Find("[data-menu-backdrop]").Click();

        Assert.Equal([new DateRange(START, REQUESTED), new DateRange(DUE, REQUESTED)], _saved);
    }

    [Fact]
    public void Closing_an_unchanged_picker_saves_nothing()
    {
        IRenderedComponent<DatePicker> picker = Open(new DateRange(START, DUE));

        picker.Find("[data-menu-backdrop]").Click();

        Assert.Empty(_saved);
        Assert.Empty(picker.FindAll("[role=dialog]"));
    }

    [Fact]
    public void Removing_the_start_date_keeps_the_due_date_and_clearing_the_due_date_clears_both()
    {
        IRenderedComponent<DatePicker> picker = Open(new DateRange(START, DUE));
        picker.Find("#due-start-clear").Click();
        Assert.Empty(picker.FindAll("#due-start"));
        picker.Find("#due-done").Click();
        picker.Find("#due").Click();

        picker.Find("#due-end-clear").Click();

        Assert.Equal([new DateRange(null, DUE), default], _saved);
    }

    [Theory]
    [InlineData("en", "A Start date needs a Due date the team has committed to.")]
    [InlineData("ar", "يحتاج تاريخ البدء إلى تاريخ استحقاق التزم به الفريق.")]
    public void A_start_date_alone_asks_for_the_due_date_and_is_never_saved(string code, string asked)
    {
        UseLanguage(code);
        IRenderedComponent<DatePicker> picker = Open(default);
        picker.Find("#due-start-add").Click();
        Pick(picker, START);

        Assert.Equal(asked, SayingOf(picker));
        Assert.True(picker.Find("#due-done").HasAttribute("disabled"));
        picker.Find("#due-end").KeyDown("Enter");
        Assert.NotEmpty(picker.FindAll("[role=dialog]"));
        picker.Find("[data-menu-backdrop]").Click();

        Assert.Empty(_saved);
    }

    [Theory]
    [InlineData("en", "The Start date cannot be after the Due date.")]
    [InlineData("ar", "لا يمكن أن يكون تاريخ البدء بعد تاريخ الاستحقاق.")]
    public void A_day_after_the_due_date_cannot_be_the_start_by_any_way(string code, string refused)
    {
        UseLanguage(code);
        IRenderedComponent<DatePicker> picker = Open(new DateRange(START, new DateOnly(2026, 12, 23)));
        picker.Find("#due-start").Focus();

        Assert.True(picker.Find("[data-date='2026-12-24']").HasAttribute("disabled"));
        Assert.Equal([false, true, true], picker.FindAll(".date-shortcuts button").Select(button => button.HasAttribute("disabled")));
        picker.Find("[data-date='2026-12-20']").KeyDown("PageDown");
        Assert.Equal("2026-12-23", picker.Find("[data-date][tabindex='0']").GetAttribute("data-date"));
        picker.Find("#due-start").Input("24 dec");
        Assert.Equal(refused, SayingOf(picker));
        picker.Find("#due-start").KeyDown("Enter");

        Assert.Empty(_saved);
        Assert.NotEmpty(picker.FindAll("[role=dialog]"));
    }

    [Fact]
    public void A_due_date_before_the_start_takes_it_back_with_it()
    {
        IRenderedComponent<DatePicker> picker = Open(new DateRange(START, DUE));

        Pick(picker, new DateOnly(2026, 12, 18));
        picker.Find("#due-done").Click();

        Assert.Equal([new DateRange(new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 18))], _saved);
    }

    [Theory]
    [InlineData("en", "fri", "Friday 25 December. Outside the work week")]
    [InlineData("ar", "٢٥/١٢", "الجمعة 25 ديسمبر. خارج أسبوع العمل")]
    public void A_line_says_which_day_was_understood_and_that_it_is_a_day_off(string code, string text, string understood)
    {
        UseLanguage(code);
        IRenderedComponent<DatePicker> picker = Open(default);

        picker.Find("#due-end").Input(text);

        Assert.Equal(understood, SayingOf(picker));
        Assert.Contains("btn-primary", picker.Find("[data-date='2026-12-25']").ClassList);
        picker.Find("#due-end").KeyDown("Enter");
        Assert.Equal([new DateRange(null, new DateOnly(2026, 12, 25))], _saved);
    }

    [Theory]
    [InlineData("en", "Hasana doesn’t understand this date. Try 28 dec, friday or +3.")]
    [InlineData("ar", "لم يُفهم هذا التاريخ. جرّب 28 ديسمبر أو الجمعة أو +3.")]
    public void A_text_not_understood_says_so_and_saves_nothing(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<DatePicker> picker = Open(new DateRange(null, DUE));

        picker.Find("#due-end").Input("soonish");

        Assert.Equal((words, "true"), (SayingOf(picker), picker.Find("#due-end").GetAttribute("aria-invalid")));
        picker.Find("#due-end").KeyDown("Enter");
        Assert.NotEmpty(picker.FindAll("[role=dialog]"));
        picker.Find("[data-menu-backdrop]").Click();
        Assert.Empty(_saved);
    }

    [Fact]
    public void A_range_typed_in_the_due_box_sets_both_dates_and_can_be_typed_over()
    {
        IRenderedComponent<DatePicker> picker = Open(new DateRange(START, DUE));

        foreach (string typed in new[] { "2", "21", "21 ", "21 -", "21 - 3", "21 - 30 dec" })
            picker.Find("#due-end").Input(typed);

        Assert.Equal("21 Dec", picker.Find("#due-start").GetAttribute("value"));
        picker.Find("#due-end").Input("30 dec");
        Assert.Equal("20 Dec", picker.Find("#due-start").GetAttribute("value"));
        picker.Find("#due-end").Input("21 - 30 dec");
        picker.Find("#due-end").KeyDown("Enter");

        Assert.Equal([new DateRange(new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 30))], _saved);
    }

    [Fact]
    public void A_date_without_a_start_takes_no_range()
    {
        DateOnly? picked = null;
        IRenderedComponent<DatePicker> picker = Render<DatePicker>(parameters => parameters
            .Add(shown => shown.Id, "due").Add(shown => shown.Label, "Requested date").Add(shown => shown.Calendar, _calendar).Add(shown => shown.ValueChanged, day => picked = day));
        picker.Find("#due").Click();

        Assert.Empty(picker.FindAll("#due-start-add"));
        picker.Find("#due-end").Input("20 - 28 dec");
        picker.Find("#due-end").KeyDown("Enter");
        Assert.Null(picked);
        picker.Find("#due-end").Input("28 dec");
        picker.Find("#due-end").KeyDown("Enter");

        Assert.Equal(DUE, picked);
    }

    [Theory]
    [InlineData("en", "Original due date: 24 Dec", "Requested date: 29 Dec", "After the Requested date, 29 Dec, the team’s leads are told.")]
    [InlineData("ar", "تاريخ الاستحقاق الأصلي: 24 ديسمبر", "التاريخ المطلوب: 29 ديسمبر", "بعد التاريخ المطلوب، 29 ديسمبر، يُبلَّغ قادة الفريق.")]
    public void The_original_and_requested_dates_are_marked_and_passing_the_latter_warns_before_it_is_picked(string code, string original, string requested, string told)
    {
        UseLanguage(code);
        TaskDetail task = DefaultServerAnswers.SETUP_TASK_DETAIL with { DueDate = DUE, OriginalDueDate = new DateOnly(2026, 12, 24), RequestedDate = REQUESTED, Requester = DefaultServerAnswers.OMAR };
        IRenderedComponent<DatePicker> picker = Open(new DateRange(null, DUE), DateNotes.From(task, DefaultServerAnswers.SARA.Id));

        Assert.Equal([original, requested], picker.FindAll(".date-marks > span").Select(mark => mark.TextContent));
        Assert.Contains("original-day", picker.Find("[data-date='2026-12-24']").ClassList);
        Assert.Contains("requested-day", picker.Find("[data-date='2026-12-29']").ClassList);
        Assert.Empty(picker.FindAll(".date-warning"));
        picker.Find("[data-date='2026-12-30']").MouseEnter();
        Assert.Empty(picker.FindAll(".date-warning"));
        picker.Find("[data-date='2026-12-30']").MouseEnter(new MouseEventArgs { MovementX = 1 });

        Assert.Equal(told, picker.Find(".date-warning").TextContent);
        AssertFitsAPhone(picker);
    }

    [Theory]
    [InlineData("en", "The Requester is told when the Due date changes.", "After the Requested date, 29 Dec, the team’s leads are told.", "This is after the Requested date, 29 Dec.")]
    [InlineData("ar", "يُبلَّغ طالب المهمة عند تغيير تاريخ الاستحقاق.", "بعد التاريخ المطلوب، 29 ديسمبر، يُبلَّغ قادة الفريق.", "هذا بعد التاريخ المطلوب، 29 ديسمبر.")]
    public void Whoever_a_change_of_the_due_date_tells_is_named_and_nobody_else(string code, string requester, string leads, string past)
    {
        UseLanguage(code);
        TaskDetail task = DefaultServerAnswers.SETUP_TASK_DETAIL with { DueDate = DUE, RequestedDate = REQUESTED, Requester = DefaultServerAnswers.OMAR };
        TaskDetail late = task with { DueDate = REQUESTED.AddDays(1) };

        Assert.Equal([requester, leads], ToldOf(task));
        Assert.Equal([requester], ToldOf(task with { RequestedDate = null }));
        Assert.Equal([leads], ToldOf(task with { Requester = null }));
        Assert.Equal([leads], ToldOf(task with { Requester = DefaultServerAnswers.SARA }));
        Assert.Equal([requester, past], ToldOf(late));
        Assert.Equal([past], ToldOf(late with { Requester = null }));
    }

    [Theory]
    [InlineData("en", "The Requester is told when the Due date changes to another day than the Requested date, 29 Dec.", "The Requester is told when the Due date changes.")]
    [InlineData("ar", "يُبلَّغ طالب المهمة إذا تغيّر تاريخ الاستحقاق إلى يوم غير التاريخ المطلوب، 29 ديسمبر.", "يُبلَّغ طالب المهمة عند تغيير تاريخ الاستحقاق.")]
    public void Accepting_tells_the_requester_only_of_another_date_than_the_requested_one(string code, string withRequested, string without)
    {
        UseLanguage(code);
        TaskDetail task = DefaultServerAnswers.SETUP_TASK_DETAIL with { DueDate = null, RequestedDate = REQUESTED, Requester = DefaultServerAnswers.OMAR };

        Assert.Equal(withRequested, ToldOf(DateNotes.ForAccepting(task, DefaultServerAnswers.SARA.Id))[0]);
        Assert.Equal([without], ToldOf(DateNotes.ForAccepting(task with { RequestedDate = null }, DefaultServerAnswers.SARA.Id)));
    }

    [Theory]
    [InlineData("en", "Clear date. Clearing the date also stops the Repeat.", "The clock is stopped while a review or a decision is waited for.")]
    [InlineData("ar", "مسح التاريخ. مسح التاريخ يوقف التكرار أيضًا.", "الوقت متوقف أثناء انتظار مراجعة أو قرار")]
    public void A_paused_date_and_a_Repeat_that_clearing_stops_are_told(string code, string clear, string paused)
    {
        UseLanguage(code);
        TaskRow row = new(1, "Task", WorkStatus.InReview, 0, DueDate: DUE, IsPaused: true);
        TaskRowRights rights = new(1, true, new TaskDateRights(1, true, true, "Art") { Stakes = new TaskDateStakes { HasRepeat = true } });
        IRenderedComponent<DatePicker> picker = Open(new DateRange(null, DUE), DateNotes.From(row, rights));

        Assert.Equal(clear, picker.Find("#due-end-clear").GetAttribute("aria-label"));
        Assert.Contains(paused, picker.Find("#due-saying").TextContent);
        picker.Find("#due-end").Input("");
        Assert.NotEmpty(picker.FindAll(".date-warning"));
        picker.Find("#due-end").KeyDown("Enter");

        Assert.Equal([default], _saved);
    }

    [Fact]
    public void A_change_by_someone_else_is_kept_but_for_the_date_picked_here()
    {
        IRenderedComponent<DatePicker> picker = Open(new DateRange(START, DUE));
        picker.Find("#due-start").Focus();
        Pick(picker, START.AddDays(1));

        picker.Render(parameters => parameters.Add(shown => shown.Value, REQUESTED));
        picker.Find("#due-done").Click();

        Assert.Equal([new DateRange(START.AddDays(1), REQUESTED)], _saved);
    }

    [Fact]
    public void A_start_someone_else_sets_while_the_due_date_is_typed_is_kept()
    {
        IRenderedComponent<DatePicker> picker = Open(new DateRange(null, new DateOnly(2026, 12, 24)));
        picker.Find("#due-end").Input("28 dec");

        picker.Render(parameters => parameters.Add(shown => shown.Start, START));
        Assert.Equal(("20 Dec", "28 dec"), (picker.Find("#due-start").GetAttribute("value"), picker.Find("#due-end").GetAttribute("value")));
        picker.Find("#due-end").KeyDown("Enter");

        Assert.Equal([new DateRange(START, DUE)], _saved);
    }

    [Fact]
    public void A_due_date_someone_else_sets_while_the_start_is_typed_is_kept()
    {
        IRenderedComponent<DatePicker> picker = Open(new DateRange(START, DUE));
        picker.Find("#due-start").Input("21 dec");

        picker.Render(parameters => parameters.Add(shown => shown.Value, REQUESTED));
        picker.Find("#due-start").KeyDown("Enter");

        Assert.Equal([new DateRange(START.AddDays(1), REQUESTED)], _saved);
    }

    [Fact]
    public void Enter_picks_a_day_of_the_calendar_and_on_the_day_already_picked_saves_both_dates()
    {
        IRenderedComponent<DatePicker> picker = Open(new DateRange(START, DUE));

        picker.Find("[data-date='2026-12-28']").KeyDown("ArrowRight");
        picker.Find("[data-date='2026-12-29']").KeyDown("Enter");
        Assert.Empty(_saved);
        Assert.NotEmpty(picker.FindAll("[role=dialog]"));
        picker.Find("[data-date='2026-12-29']").KeyDown("Enter");

        Assert.Equal([new DateRange(START, REQUESTED)], _saved);
        Assert.Empty(picker.FindAll("[role=dialog]"));
    }

    [Fact]
    public void What_a_day_is_marked_for_is_listed_with_the_comma_of_the_language()
    {
        UseLanguage("ar");
        DateOnly friday = new(2026, 12, 25);
        TaskDetail task = DefaultServerAnswers.SETUP_TASK_DETAIL with { DueDate = DUE, OriginalDueDate = friday, RequestedDate = friday };

        IElement day = Open(new DateRange(null, DUE), DateNotes.From(task, DefaultServerAnswers.SARA.Id)).Find("[data-date='2026-12-25']");

        Assert.Equal("25 ديسمبر، تاريخ الاستحقاق الأصلي، التاريخ المطلوب", day.GetAttribute("aria-label"));
        Assert.Equal("تاريخ الاستحقاق الأصلي، التاريخ المطلوب، خارج أسبوع العمل", day.GetAttribute("title"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_keyboard_of_a_phone_opens_only_when_a_box_is_tapped(bool isPhone)
    {
        StubBrowserElements elements = new() { IsPhone = isPhone };
        Services.AddSingleton<IBrowserElements>(elements);

        IRenderedComponent<DatePicker> picker = Open(new DateRange(null, DUE));
        picker.Find("#due-start-add").Click();

        Assert.Equal(isPhone ? [] : ["due-end", "due-start"], elements.Written);
        Assert.Equal(isPhone ? 2 : 0, JSInterop.Invocations.Count(invocation => invocation.Identifier.EndsWith(".focus", StringComparison.Ordinal)));
    }

    [Fact]
    public void Picking_one_end_of_a_range_leaves_the_focus_in_the_month_of_the_other()
    {
        IRenderedComponent<DatePicker> picker = Open(new DateRange(START, new DateOnly(2027, 1, 6)));
        picker.Find("#due-start").Focus();

        Pick(picker, START.AddDays(1));

        JSInterop.VerifyFocusAsyncInvoke();
        Assert.Equal("2027-01-06", picker.Find("[data-date][tabindex='0']").GetAttribute("data-date"));
    }

    [Fact]
    public void The_button_that_saves_a_text_is_scrolled_to_once_it_shows()
    {
        IRenderedComponent<DatePicker> picker = Open(new DateRange(null, DUE));
        Assert.Equal(["due-menu"], _elements.Shown);

        picker.Find("#due-end").Input("+");
        picker.Find("#due-end").Input("+3");

        Assert.Equal(["due-menu", "due-done"], _elements.Shown);
    }

    [Fact]
    public void Focus_is_back_on_the_button_before_saving_may_take_the_button_away()
    {
        List<int> focusedWhenSaved = [];
        IRenderedComponent<DatePicker> picker = Render<DatePicker>(parameters => parameters
            .Add(shown => shown.Id, "requested")
            .Add(shown => shown.Label, "Requested date")
            .Add(shown => shown.Calendar, _calendar)
            .Add(shown => shown.ValueChanged, _ => focusedWhenSaved.Add(JSInterop.Invocations.Count(invocation => invocation.Identifier.EndsWith(".focus", StringComparison.Ordinal)))));
        picker.Find("#requested").Click();

        Pick(picker, DUE);

        Assert.Equal([1], focusedWhenSaved);
    }

    private static void Pick(IRenderedComponent<DatePicker> picker, DateOnly day) => picker.Find($"[data-date='{day:yyyy-MM-dd}']").Click();

    private static string SayingOf(IRenderedComponent<DatePicker> picker) => picker.Find("#due-saying > div").TextContent.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty);

    private string[] ToldOf(TaskDetail task) => ToldOf(DateNotes.From(task, DefaultServerAnswers.SARA.Id));

    /// <summary>What the picker says of <paramref name="notes" /> under the date it holds.</summary>
    private string[] ToldOf(DateNotes? notes) => Open(new DateRange(null, notes!.DueDate), notes).FindAll("#due-saying > div").Skip(1).Select(line => line.TextContent).ToArray();

    private IRenderedComponent<DatePicker> Open(DateRange dates, DateNotes? notes = null)
    {
        _open = Render<DatePicker>(parameters => parameters
            .Add(shown => shown.Id, "due")
            .Add(shown => shown.Label, "Due date")
            .Add(shown => shown.Calendar, _calendar)
            .Add(shown => shown.IsClearable, true)
            .Add(shown => shown.HasShortcuts, true)
            .Add(shown => shown.HasStart, true)
            .Add(shown => shown.Start, dates.Start)
            .Add(shown => shown.Value, dates.End)
            .Add(shown => shown.Notes, notes)
            .Add(shown => shown.RangeChanged, range =>
            {
                _saved.Add(range);
                _open!.Render(changed => changed.Add(shown => shown.Start, range.Start).Add(shown => shown.Value, range.End));
            }));
        _open.Find("#due").Click();
        return _open;
    }
}
