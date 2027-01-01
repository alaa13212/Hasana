using Hasana.Application.Filtering;
using Hasana.Application.Search;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tests;

public sealed class SearchOperatorTests
{
    private static readonly IReadOnlyDictionary<string, SearchOperator> NAMES = SearchOperators.NamesWith([new KeyValuePair<string, SearchOperator>("المكلف", SearchOperator.Assignee)]);

    [Fact]
    public void English_names_work_in_any_case_beside_the_translated_ones()
    {
        IReadOnlyList<SearchToken> tokens = SearchOperators.Tokens("fix ASSIGNEE:me المكلف:me due:today", NAMES);

        Assert.Equal([SearchOperator.Assignee, SearchOperator.Assignee, SearchOperator.Due], tokens.Select(token => token.Operator));
        Assert.Equal(["me", "me", "today"], tokens.Select(token => token.Value));
    }

    [Fact]
    public void A_quoted_value_holds_spaces_and_an_unclosed_quote_runs_to_the_end()
    {
        IReadOnlyList<SearchToken> tokens = SearchOperators.Tokens("project:\"Spring release\" tag:\"Big", NAMES);

        Assert.Equal(["Spring release", "Big"], tokens.Select(token => token.Value));
        Assert.Equal((0, 24), (tokens[0].Start, tokens[0].Length));
    }

    [Theory]
    [InlineData("nothing here")]
    [InlineData("unknown:me")]
    [InlineData("a:b:c")]
    [InlineData("http://example.test")]
    public void Text_without_a_known_operator_has_no_tokens(string text) => Assert.Empty(SearchOperators.Tokens(text, NAMES));

    [Fact]
    public void An_operator_with_nothing_after_the_colon_is_a_token_with_an_empty_value()
    {
        SearchToken token = Assert.Single(SearchOperators.Tokens("fix tag:", NAMES));

        Assert.Equal((SearchOperator.Tag, string.Empty), (token.Operator, token.Value));
    }

    [Fact]
    public void Values_that_need_no_lookup_become_conditions_and_leave_the_words()
    {
        SearchTyped typed = TypedConditions.Tasks.Extract("fix  assignee:me is:open due:next-week the bug", NAMES);

        Assert.Equal("fix the bug", typed.Words);
        Assert.Equal([FilterField.Assignee, FilterField.Status, FilterField.DueDate], typed.Conditions.Select(condition => condition.Field));
        Assert.Equal([FilterValues.ME], typed.Conditions[0].Values);
        Assert.Equal(FilterOperator.IsNot, typed.Conditions[1].Operator);
        Assert.Equal(RelativeDay.NextWeek, typed.Conditions[2].Date!.Kind);
    }

    [Fact]
    public void A_value_never_picked_stays_in_the_words()
    {
        SearchTyped typed = TypedConditions.Tasks.Extract("assignee:mona is:later due:someday tag:me", NAMES);

        Assert.Equal("assignee:mona is:later due:someday tag:me", typed.Words);
        Assert.Empty(typed.Conditions);
    }

    [Fact]
    public void A_settled_extract_leaves_the_token_still_being_typed()
    {
        SearchTyped typed = TypedConditions.Tasks.ExtractSettled("is:done assignee:me", NAMES);

        Assert.Equal("assignee:me", typed.Words);
        Assert.Equal(FilterField.Status, Assert.Single(typed.Conditions).Field);
    }

    [Fact]
    public void Open_means_not_closed_and_done_means_completed()
    {
        FilterCondition open = TypedConditions.Tasks.ConditionOf(SearchOperator.Is, "open")!;
        FilterCondition done = TypedConditions.Tasks.ConditionOf(SearchOperator.Is, "DONE")!;

        Assert.Equal(FilterOperator.IsNot, open.Operator);
        Assert.Equal([nameof(WorkStatus.Done), nameof(WorkStatus.Approved), nameof(WorkStatus.Rejected)], open.Values);
        Assert.Equal(FilterOperator.Is, done.Operator);
        Assert.Equal([nameof(WorkStatus.Done), nameof(WorkStatus.Approved)], done.Values);
    }

    [Theory]
    [InlineData("today", RelativeDay.Today, 0)]
    [InlineData("this-month", RelativeDay.ThisMonth, 0)]
    [InlineData("+3d", RelativeDay.DaysAhead, 3)]
    [InlineData("-10d", RelativeDay.DaysAgo, 10)]
    [InlineData("+999999d", RelativeDay.DaysAhead, FilterDate.MAX_COUNT)]
    [InlineData("next-14d", RelativeDay.NextDays, 14)]
    [InlineData("LAST-7d", RelativeDay.LastDays, 7)]
    public void A_due_value_is_a_period_or_a_count_of_days(string value, RelativeDay kind, int count)
    {
        FilterDate date = TypedConditions.Tasks.ConditionOf(SearchOperator.Due, value)!.Date!;

        Assert.Equal((kind, count), (date.Kind, date.Count));
    }

    [Fact]
    public void A_due_value_may_be_a_written_date_and_nothing_else_is_one()
    {
        Assert.Equal(new DateOnly(2026, 12, 25), TypedConditions.Tasks.ConditionOf(SearchOperator.Due, "2026-12-25")!.Date!.On);
        Assert.Null(TypedConditions.Tasks.ConditionOf(SearchOperator.Due, "2026-13-45"));
        Assert.Null(TypedConditions.Tasks.ConditionOf(SearchOperator.Due, "3d"));
        Assert.Null(TypedConditions.Tasks.ConditionOf(SearchOperator.Due, "soon"));
    }

    [Theory]
    [InlineData("2027-01-01..2027-01-31", "2027-01-01", "2027-01-31")]
    [InlineData("2027-01-01..", "2027-01-01", null)]
    [InlineData("..2027-01-31", null, "2027-01-31")]
    public void A_due_value_may_be_a_span_open_at_either_end_and_is_written_back_the_same(string value, string? from, string? to)
    {
        FilterCondition condition = TypedConditions.Tasks.ConditionOf(SearchOperator.Due, value)!;

        Assert.Equal((RelativeDay.Between, Day(from), Day(to)), (condition.Date!.Kind, condition.Date.From, condition.Date.To));
        Assert.Equal(value, TypedConditions.ValueOf(condition)?.Text);

        static DateOnly? Day(string? text) => text is null ? null : DateOnly.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("2027-01-31..2027-01-01")]
    [InlineData("2027-01-01..soon")]
    [InlineData("next-d")]
    [InlineData("next--3d")]
    public void A_span_that_is_empty_backwards_or_unreadable_stays_in_the_words(string value) => Assert.Null(TypedConditions.Tasks.ConditionOf(SearchOperator.Due, value));

    [Theory]
    [InlineData(SearchOperator.Assignee, FilterField.Assignee)]
    [InlineData(SearchOperator.Team, FilterField.AssigneeTeam)]
    [InlineData(SearchOperator.Tag, FilterField.Tag)]
    [InlineData(SearchOperator.Form, FilterField.Form)]
    public void None_typed_after_an_operator_asks_for_tasks_without_one(SearchOperator searchOperator, FilterField field)
    {
        FilterCondition condition = TypedConditions.Tasks.ConditionOf(searchOperator, "none")!;

        Assert.Equal((field, FilterOperator.Is, true, 0), (condition.Field, condition.Operator, condition.HasNone, condition.Values.Count));
        Assert.True(FilterRules.IsValid(new FilterGroup { Conditions = [condition] }));
        Assert.Equal("none", TypedConditions.ValueOf(condition)?.Text);
    }

    [Fact]
    public void A_start_value_is_read_like_a_due_value_and_tests_the_start_date()
    {
        FilterCondition condition = TypedConditions.Tasks.ConditionOf(SearchOperator.Start, "+3d")!;

        Assert.Equal((FilterField.StartDate, RelativeDay.DaysAhead, 3), (condition.Field, condition.Date!.Kind, condition.Date.Count));
        Assert.Equal("+3d", TypedConditions.ValueOf(condition)?.Text);
        Assert.Equal(TypedConditions.Tasks.ValuesOf(SearchOperator.Due).Select(value => value.Text), TypedConditions.Tasks.ValuesOf(SearchOperator.Start).Select(value => value.Text));
        Assert.Equal(SearchOperator.Start, SearchOperators.EnglishNames["start"]);
    }

    [Fact]
    public void A_related_value_names_a_task_and_tests_the_Related_to_field()
    {
        FilterCondition condition = TypedConditions.Tasks.ConditionOf(SearchOperator.Related, 42);

        Assert.Equal((FilterField.RelatedTo, FilterOperator.Is), (condition.Field, condition.Operator));
        Assert.Equal(["42"], condition.Values);
        Assert.Equal((FilterField.RelatedTo, FilterValueType.Task), (TypedConditions.Tasks.FieldOf(SearchOperator.Related), SearchOperators.NamedTypeOf(SearchOperator.Related)));
        Assert.Equal([SearchOperators.NONE], TypedConditions.Tasks.ValuesOf(SearchOperator.Related).Select(value => value.Text));
        Assert.Null(TypedConditions.Tasks.ConditionOf(SearchOperator.Related, "me"));
        Assert.Equal(SearchOperator.Related, SearchOperators.EnglishNames["related"]);
        Assert.True(FilterRules.IsValid(new FilterGroup { Conditions = [condition] }));
        Assert.False(FilterRules.IsValid(new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.RelatedTo, Operator = FilterOperator.Is, Values = ["x"] }] }));
    }

    [Fact]
    public void Every_condition_an_operator_writes_is_one_a_filter_can_run()
    {
        FilterGroup filter = new()
        {
            Conditions =
            [
                TypedConditions.Tasks.ConditionOf(SearchOperator.Team, FilterValues.ME)!,
                TypedConditions.Tasks.ConditionOf(SearchOperator.Project, 4),
                TypedConditions.Tasks.ConditionOf(SearchOperator.Section, 5),
                TypedConditions.Tasks.ConditionOf(SearchOperator.Tag, 6),
                TypedConditions.Tasks.ConditionOf(SearchOperator.Follower, 7),
                TypedConditions.Tasks.ConditionOf(SearchOperator.Reviewer, 8),
                TypedConditions.Tasks.ConditionOf(SearchOperator.Requester, 9),
                TypedConditions.Tasks.ConditionOf(SearchOperator.Is, "open")!,
                TypedConditions.Tasks.ConditionOf(SearchOperator.Due, "+3d")!,
                TypedConditions.Tasks.ConditionOf(SearchOperator.Start, "today")!,
            ],
        };

        Assert.True(FilterRules.IsValid(filter));
        Assert.Equal(filter.Conditions.Count, FilterAddress.Read(FilterAddress.Write(filter))!.Conditions.Count);
    }

    [Fact]
    public void Only_people_and_teams_take_me()
    {
        Assert.Equal([FilterValues.ME, SearchOperators.NONE], TypedConditions.Tasks.ValuesOf(SearchOperator.Requester).Select(value => value.Text));
        Assert.Equal([FilterValues.ME, SearchOperators.NONE], TypedConditions.Tasks.ValuesOf(SearchOperator.Team).Select(value => value.Text));
        Assert.Equal([SearchOperators.NONE], TypedConditions.Tasks.ValuesOf(SearchOperator.Project).Select(value => value.Text));
        Assert.Equal([FilterValues.ME], TypedConditions.Projects.ValuesOf(SearchOperator.Team).Select(value => value.Text));
        Assert.Null(TypedConditions.Tasks.ConditionOf(SearchOperator.Project, FilterValues.ME));
    }

    [Fact]
    public void A_token_is_cut_out_of_the_text_with_the_spaces_around_it()
    {
        SearchToken token = Assert.Single(SearchOperators.Tokens("fix  tag:big  now", NAMES));

        Assert.Equal("fix now", SearchOperators.Without("fix  tag:big  now", token));
    }

    [Fact]
    public void Form_names_a_form_and_waits_for_a_pick()
    {
        FilterCondition condition = TypedConditions.Tasks.ConditionOf(SearchOperator.Form, 7);

        Assert.Equal((FilterField.Form, FilterOperator.Is), (condition.Field, condition.Operator));
        Assert.Equal(["7"], condition.Values);
        Assert.Equal(FilterValueType.Form, SearchOperators.NamedTypeOf(SearchOperator.Form));
        Assert.Equal("form:banner", TypedConditions.Tasks.Extract("form:banner", NAMES).Words);
        Assert.False(TypedConditions.Projects.IsFor(SearchOperator.Form));
    }
}
