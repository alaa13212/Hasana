using Hasana.Application.Filtering;
using Hasana.Application.Settings;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a condition finds that asks for nobody or none beside other values, and one that names a span of days.</summary>
public sealed class NoneAndSpanFilterTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private long _project;

    private DateOnly Today => DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Lead));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task One_condition_finds_the_tasks_of_the_reader_or_nobody_and_its_opposite_exactly_the_others()
    {
        long mine = await TaskAsync("Mine", _mona);
        long saras = await TaskAsync("Sara's", _sara);
        long nobodys = await TaskAsync("Nobody's");
        FilterCondition either = new() { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [FilterValues.ME], HasNone = true };
        FilterCondition nobody = new() { Field = FilterField.Assignee, Operator = FilterOperator.Is, HasNone = true };

        Assert.Equal([mine, nobodys], await FindAsync(either));
        Assert.Equal([saras], await FindAsync(either.With(FilterOperator.IsNot)));
        Assert.Equal([nobodys], await FindAsync(nobody));
        Assert.Equal([mine, saras], await FindAsync(nobody.With(FilterOperator.IsNot)));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => FindAsync(nobody.With(FilterOperator.IsEmpty)));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => FindAsync(new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is, HasNone = true }));
    }

    [Fact]
    public async Task None_stands_beside_tags_and_followers_too()
    {
        long plain = await TaskAsync("Plain");
        long urgent = await TaskAsync("Urgent");
        long later = await TaskAsync("Later");
        await _mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = urgent, Name = "Urgent" }, Ct);
        await _mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = later, Name = "Later" }, Ct);
        FilterChoices choices = await _workspace.Server.Api<ITaskFilterService>(_mona.Browser).GetChoicesAsync(null, Ct);
        long tag = choices.Tags.Single(item => item.Name == "Urgent").Id;
        FilterCondition either = new() { Field = FilterField.Tag, Operator = FilterOperator.Is, Values = [$"{tag}"], HasNone = true };

        Assert.Equal([plain, urgent], await FindAsync(either));
        Assert.Equal([later], await FindAsync(either.With(FilterOperator.IsNot)));
    }

    [Fact]
    public async Task None_is_not_the_option_of_a_Dropdown_called_none()
    {
        long field = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _project, Name = "Size", Kind = CustomFieldKind.Dropdown, OptionNames = ["None", "Large"] }, Ct);
        IReadOnlyList<CustomFieldOptionSummary> options = (await _mona.Fields.GetProjectFieldsAsync(_project, Ct)).Single().Options;
        long empty = await TaskAsync("Empty");
        long none = await TaskAsync("Option none");
        long large = await TaskAsync("Large");
        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = none, FieldId = field, OptionId = options[0].Id }, Ct);
        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = large, FieldId = field, OptionId = options[1].Id }, Ct);

        Assert.Equal([none], await FindAsync(Size(false, "none")));
        Assert.Equal([empty], await FindAsync(Size(true)));
        Assert.Equal([empty, none], await FindAsync(Size(true, "None")));
        Assert.Equal([none, large], await FindAsync(Size(true).With(FilterOperator.IsNot)));
        Assert.Equal([large], await FindAsync(Size(true, "None").With(FilterOperator.IsNot)));
    }

    [Fact]
    public async Task The_next_and_last_so_many_days_take_in_today_and_a_span_its_own_ends()
    {
        long before = await DueAsync(-15);
        long first = await DueAsync(-14);
        long today = await DueAsync(0);
        long last = await DueAsync(14);
        long after = await DueAsync(15);
        long undated = await TaskAsync("Undated");

        Assert.Equal([today, last], await FindAsync(Due(Next(14))));
        Assert.Equal([first, today], await FindAsync(Due(Last(14))));
        Assert.Equal([today], await FindAsync(Due(Next(0))));
        Assert.Equal([after], await FindAsync(Due(Next(14)).With(FilterOperator.After)));
        Assert.Equal([before, first], await FindAsync(Due(Next(14)).With(FilterOperator.Before)));
        Assert.Equal([first, today, last], await FindAsync(Due(Between(Today.AddDays(-14), Today.AddDays(14)))));
        Assert.Equal([last, after], await FindAsync(Due(Between(Today.AddDays(1), null))));
        Assert.Equal([before, first, today], await FindAsync(Due(Between(null, Today))));
        Assert.Equal([today], await FindAsync(Due(Between(Today, Today))));
        Assert.Empty(await FindAsync(Due(Between(null, Today)).With(FilterOperator.Before)));
        Assert.Empty(await FindAsync(Due(Between(Today, null)).With(FilterOperator.After)));
        Assert.Equal([before, first, today, last, after], await FindAsync(Due(Between(Today, null)).With(FilterOperator.OnOrBefore)));
        Assert.Equal([before, first, today, last, after, undated], await FindAsync(Due(Between(null, null))));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => FindAsync(Due(Between(Today, Today.AddDays(-1)))));
    }

    [Theory]
    [InlineData("Pacific/Kiritimati")]
    [InlineData("Pacific/Honolulu")]
    public async Task A_span_of_moments_starts_and_ends_at_midnight_in_the_organisation_s_time_zone(string timeZone)
    {
        IOrganisationSettingsService settings = _workspace.Server.Api<IOrganisationSettingsService>(_workspace.Admin.Browser);
        OrganisationSettingsForm form = (await settings.GetAsync(Ct)).ToForm();
        form.TimeZone = timeZone;
        await settings.ChangeAsync(form, Ct);
        TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById(timeZone);
        DateTime midnight = TimeZoneInfo.ConvertTime(_workspace.Server.Clock.GetUtcNow(), zone).Date;
        DateTimeOffset start = new DateTimeOffset(midnight, zone.GetUtcOffset(midnight)).ToUniversalTime();
        long early = await CreatedAsync(start.AddDays(-2).AddSeconds(-1));
        long first = await CreatedAsync(start.AddDays(-2));
        long today = await CreatedAsync(start.AddDays(1).AddSeconds(-1));
        long tomorrow = await CreatedAsync(start.AddDays(1));
        DateOnly day = DateOnly.FromDateTime(midnight);

        Assert.Equal([first, today], await FindAsync(Created(Last(2))));
        Assert.Equal([first, today], await FindAsync(Created(Between(day.AddDays(-2), day))));
        Assert.Equal([tomorrow], await FindAsync(Created(Between(day.AddDays(1), null))));
        Assert.Equal([early], await FindAsync(Created(Between(null, day.AddDays(-3)))));
        Assert.Equal([early, first, today, tomorrow], await FindAsync(Created(Between(DateOnly.MinValue, DateOnly.MaxValue))));
    }

    [Fact]
    public async Task A_saved_view_keeps_none_and_a_span()
    {
        FilterGroup where = new()
        {
            Conditions =
            [
                new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.IsNot, Values = [FilterValues.ME], HasNone = true },
                Due(Next(14)),
                Due(Between(null, Today)),
            ],
        };
        ISavedViewService views = _workspace.Server.Api<ISavedViewService>(_mona.Browser);
        SavedViewTarget page = new() { Page = SavedViewPage.Project, ProjectId = _project };

        await views.SaveDefaultAsync(new SaveDefaultForm { Target = page, Settings = new SavedViewSettings { Where = where } }, Ct);

        List<FilterCondition> read = (await views.GetDefaultAsync(page, Ct)).View!.Settings.Where!.Conditions;
        Assert.All(where.Conditions.Zip(read), pair => Assert.True(pair.First.AsksSameAs(pair.Second)));
    }

    [Fact]
    public async Task Typed_operators_find_what_has_none_and_what_is_in_a_span()
    {
        long mine = await TaskAsync("Poster one", _mona);
        long soon = await DueAsync(3);

        Assert.Equal([soon], await SearchAsync(new SearchForm { Text = "assignee:none" }));
        Assert.Equal([soon], await SearchAsync(new SearchForm { Text = "due:next-14d" }));
        Assert.Equal([soon], await SearchAsync(new SearchForm { Text = $"due:{Today:yyyy-MM-dd}.." }));
        Assert.Equal([mine, soon], await SearchAsync(new SearchForm { Text = "tag:none" }));
    }

    private static FilterDate Next(int count) => new() { Kind = RelativeDay.NextDays, Count = count };

    private static FilterDate Last(int count) => new() { Kind = RelativeDay.LastDays, Count = count };

    private static FilterDate Between(DateOnly? from, DateOnly? to) => new() { Kind = RelativeDay.Between, From = from, To = to };

    private static FilterCondition Due(FilterDate date) => new() { Field = FilterField.DueDate, Operator = FilterOperator.Is, Date = date };

    private static FilterCondition Created(FilterDate date) => new() { Field = FilterField.CreatedOn, Operator = FilterOperator.Is, Date = date };

    private static FilterCondition Size(bool hasNone, params string[] options) =>
        new() { Field = FilterField.CustomField, CustomName = "Size", CustomKind = CustomFieldKind.Dropdown, Operator = FilterOperator.Is, Values = [.. options], HasNone = hasNone };

    private Task<long[]> FindAsync(FilterCondition condition) => SearchAsync(new SearchForm { Where = new FilterGroup { Conditions = [condition] } });

    private async Task<long[]> SearchAsync(SearchForm form) =>
        (await _workspace.Server.Api<ISearchService>(_mona.Browser).SearchAsync(form, Ct)).Tasks.Items.Select(task => task.Id).Order().ToArray();

    private async Task<long> TaskAsync(string name, TestWorkspace.Member? assignee = null)
    {
        long task = await _mona.QuickAddAsync(_project, name);
        if (assignee is not null)
            await _mona.AssignAsync(task, assignee.Id);

        return task;
    }

    private async Task<long> DueAsync(int daysAway)
    {
        long task = await TaskAsync($"Due {daysAway}");
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.Tasks.Where(item => item.Id == task).ExecuteUpdateAsync(set => set.SetProperty(item => item.DueDate, Today.AddDays(daysAway)), Ct);
        return task;
    }

    private async Task<long> CreatedAsync(DateTimeOffset at)
    {
        long task = await TaskAsync("Made");
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.Tasks.Where(item => item.Id == task).ExecuteUpdateAsync(set => set.SetProperty(item => item.CreatedAt, at), Ct);
        return task;
    }
}
