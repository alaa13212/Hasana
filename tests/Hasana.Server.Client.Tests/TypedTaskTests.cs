using Hasana.Application.People;
using Hasana.Application.Setup;
using Hasana.Application.Tasks;
using Hasana.Domain.Calendar;
using Hasana.Server.Client.Calendar;
using Hasana.Server.Client.Components;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What the line of a new task says besides its name.</summary>
public sealed class TypedTaskTests
{
    private const long OMAR = 2;
    private const long YUSUF = 4;

    /// <summary>A Monday.</summary>
    private static readonly DateTimeOffset NOW = new(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<PersonSummary> PEOPLE =
        [new(1, "Layla Omar", string.Empty), new(OMAR, "Omar Haddad", string.Empty), new(3, "أحمد الحربي", string.Empty), new(YUSUF, "Yusuf Karim", string.Empty)];

    [Theory]
    [InlineData("Draft the post", "Draft the post", null, null)]
    [InlineData("Draft the post @omar Friday", "Draft the post", OMAR, "2026-12-18")]
    [InlineData("Draft the post by Friday @Omar Haddad", "Draft the post", OMAR, "2026-12-18")]
    [InlineData("@yu draft the post tomorrow", "draft the post", YUSUF, "2026-12-15")]
    [InlineData("Draft the post @Karim", "Draft the post", YUSUF, null)]
    [InlineData("Draft the post due on 5 Jan", "Draft the post", null, "2027-01-05")]
    [InlineData("Draft the post next week", "Draft the post", null, "2026-12-20")]
    [InlineData("Print the flyers @omar next friday", "Print the flyers", OMAR, "2026-12-25")]
    [InlineData("Print the flyers by this Friday", "Print the flyers", null, "2026-12-18")]
    [InlineData("اطبع المنشورات في يوم الجمعة القادم", "اطبع المنشورات", null, "2026-12-25")]
    [InlineData("اكتب الإعلان @احمد غدا", "اكتب الإعلان", 3L, "2026-12-15")]
    [InlineData("اكتب الإعلان بحلول يوم الجمعة", "اكتب الإعلان", null, "2026-12-18")]
    public void A_person_and_a_last_day_leave_the_name(string text, string name, long? person, string? day)
    {
        TypedTask typed = TypedTask.Read(text, ReadingOf(YUSUF, canDateAny: true));

        Assert.Equal((name, person, day is null ? null : DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture)), (typed.Name, typed.Assignee?.Id, typed.Day?.Day));
    }

    [Theory]
    [InlineData("Draft @", new long[] { YUSUF, 1, OMAR, 3 })]
    [InlineData("@", new long[] { YUSUF, 1, OMAR, 3 })]
    [InlineData("Draft @oma", new long[] { OMAR, 1 })]
    [InlineData("Draft @yus", null)]
    [InlineData("Draft @ ", null)]
    [InlineData("Draft @oma ", null)]
    [InlineData("mail@", null)]
    [InlineData("Draft @yusuf with @", null)]
    public void An_at_sign_at_the_end_offers_its_maker_then_everybody_and_a_started_name_those_it_fits(string text, long[]? offered) =>
        Assert.Equal(offered, OfferedPeople.Read(text, ReadingOf(YUSUF, canDateAny: true))?.People.Select(person => person.Id));

    [Fact]
    public void Naming_somebody_offered_leaves_room_for_more_words()
    {
        const string text = "Draft @oma";
        OfferedPeople offered = OfferedPeople.Read(text, ReadingOf(YUSUF, canDateAny: true))!;

        Assert.Equal("Draft @Omar Haddad ", offered.Name(offered.People[0], text));
    }

    [Theory]
    [InlineData("Friday")]
    [InlineData("by Friday")]
    [InlineData("Next Friday")]
    [InlineData("الجمعة القادمة")]
    [InlineData("@Omar")]
    [InlineData("Order 12")]
    [InlineData("Compare 3/4")]
    [InlineData("Friday prayers rota")]
    [InlineData("Write to omar@alnoor.example")]
    [InlineData("Ask @Khalid")]
    [InlineData("Meet at 5 @ noon")]
    public void Other_words_and_a_line_without_a_name_beside_them_stay_as_typed(string text)
    {
        TypedTask typed = TypedTask.Read(text, ReadingOf(YUSUF, canDateAny: true));

        Assert.Equal(new TypedTask(text), typed);
    }

    [Fact]
    public void Words_asked_to_be_kept_stay_in_the_name()
    {
        TypedTask typed = TypedTask.Read("Plan @Omar Friday", ReadingOf(YUSUF, canDateAny: true) with { Kept = new HashSet<string> { "Friday" } });
        Assert.Equal(("Plan Friday", OMAR, null), (typed.Name, typed.Assignee?.Id, typed.Day));

        typed = TypedTask.Read("Plan @Omar Friday", ReadingOf(YUSUF, canDateAny: true) with { Kept = new HashSet<string> { "@Omar" } });
        Assert.Equal(("Plan @Omar", null, new DateOnly(2026, 12, 18)), (typed.Name, typed.Assignee, typed.Day?.Day));
    }

    [Fact]
    public void A_name_several_people_have_offers_them_with_first_names_first() =>
        Assert.Equal(["Omar Haddad", "Layla Omar"], TypedTask.Read("Plan @omar", ReadingOf(YUSUF, canDateAny: true)).Person!.Matches.Select(person => person.Name));

    [Fact]
    public void A_day_makes_the_task_its_makers_own_where_they_may_only_date_that()
    {
        Assert.Equal((YUSUF, "Plan", false), Facts(TypedTask.Read("Plan Friday", ReadingOf(YUSUF, canDateAny: false))));
        Assert.Equal((YUSUF, "Plan", false), Facts(TypedTask.Read("Plan @Yusuf Friday", ReadingOf(YUSUF, canDateAny: false))));
        Assert.Equal((OMAR, "Plan Friday", true), Facts(TypedTask.Read("Plan @Omar Friday", ReadingOf(YUSUF, canDateAny: false))));
        Assert.Equal((null, "Plan Friday", false), Facts(TypedTask.Read("Plan Friday", ReadingOf(99, canDateAny: false))));

        static (long? AssigneeId, string Name, bool IsDayRefused) Facts(TypedTask typed) => (typed.Assignee?.Id, typed.Name, typed.IsDayRefused);
    }

    private static TypedTaskReading ReadingOf(long makerId, bool canDateAny) =>
        new(new NewTaskReach(PEOPLE, canDateAny), makerId, new TypedDates(new WorkingCalendar(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"), new FakeTimeProvider(NOW))), new HashSet<string>());
}
