using Hasana.Application.Filtering;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tests;

/// <summary>How a filter takes conditions in and gives them up, and when two conditions ask the same.</summary>
public sealed class FilterGroupTests
{
    [Fact]
    public void A_condition_joins_the_others_the_way_they_hold()
    {
        FilterGroup every = new() { Conditions = [Status(WorkStatus.ToDo)] };
        FilterGroup any = new() { IsAny = true, Conditions = [Status(WorkStatus.ToDo), Assigned("7")] };

        Assert.False(every.Joined(Assigned("7")).IsAny);
        Assert.True(any.Joined(Assigned("8")).IsAny);
        Assert.Equal(3, any.Joined(Assigned("8")).Conditions.Count);
        Assert.True(any.Without(0).Joined(Assigned("8")).IsAny);
    }

    [Fact]
    public void One_condition_alone_holds_as_every_one_whatever_the_group_says() =>
        Assert.True(new FilterGroup { IsAny = true, Conditions = [Assigned("7")] }.IsEvery);

    [Fact]
    public void Taking_a_group_out_leaves_the_conditions_and_the_other_groups()
    {
        FilterGroup first = new() { Conditions = [Assigned("7")] };
        FilterGroup second = new() { Conditions = [Assigned("8")] };
        FilterGroup filter = new() { Conditions = [Status(WorkStatus.Done)], Groups = [first, second] };

        FilterGroup left = filter.WithoutGroup(first);

        Assert.Same(second, Assert.Single(left.Groups));
        Assert.Single(left.Conditions);
    }

    [Fact]
    public void Conditions_ask_the_same_whatever_the_order_of_their_values()
    {
        Assert.True(Status(WorkStatus.ToDo, WorkStatus.Done).AsksSameAs(Status(WorkStatus.Done, WorkStatus.ToDo)));
        Assert.False(Status(WorkStatus.ToDo).AsksSameAs(Status(WorkStatus.Done)));
        Assert.False(Due(RelativeDay.ThisWeek).AsksSameAs(Due(RelativeDay.NextWeek)));
        Assert.True(Nobody().AsksSameAs(Nobody()));
        Assert.False(Nobody("7").AsksSameAs(Assigned("7")));
        Assert.False(Span(new DateOnly(2027, 1, 1), null).AsksSameAs(Span(null, new DateOnly(2027, 1, 1))));
        Assert.True(Due(RelativeDay.ThisWeek).IsOnFieldOf(Due(RelativeDay.NextWeek)));
        Assert.True(Custom("Size").IsOnFieldOf(Custom("size")));
        Assert.False(Custom("Size").IsOnFieldOf(Custom("Shape")));
    }

    [Fact]
    public void A_condition_without_the_value_its_comparison_takes_is_unanswered()
    {
        Assert.True(Status().IsUnanswered);
        Assert.True(new FilterCondition { Field = FilterField.DueDate, Operator = FilterOperator.Is, Date = new FilterDate { Kind = RelativeDay.On } }.IsUnanswered);
        Assert.False(Due(RelativeDay.Today).IsUnanswered);
        Assert.False(new FilterCondition { Field = FilterField.DueDate, Operator = FilterOperator.IsEmpty }.IsUnanswered);
        Assert.False(new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.Is, HasNone = true }.IsUnanswered);
        Assert.True(Span(null, null).IsUnanswered);
        Assert.False(Span(null, new DateOnly(2027, 1, 31)).IsUnanswered);
        Assert.False(new FilterCondition { Field = FilterField.Late, Operator = FilterOperator.Is }.IsUnanswered);
    }

    [Fact]
    public void Only_a_field_picked_from_a_list_that_can_be_empty_takes_none_and_such_a_field_has_no_other_way_to_ask()
    {
        Assert.True(IsValid(Nobody("7")));
        Assert.False(IsValid(new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is, HasNone = true }));
        Assert.False(IsValid(new FilterCondition { Field = FilterField.DueDate, Operator = FilterOperator.IsEmpty, HasNone = true }));
        Assert.False(IsValid(new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.IsEmpty }));
        Assert.True(IsValid(new FilterCondition { Field = FilterField.DueDate, Operator = FilterOperator.IsEmpty }));
    }

    [Fact]
    public void A_page_link_keeps_none_apart_from_an_option_called_none_and_both_ends_of_a_span()
    {
        FilterCondition option = Custom("Size");
        option.Values = ["none"];
        FilterCondition none = Custom("Size");
        (none.Values, none.HasNone) = ([], true);
        FilterCondition span = Span(new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31));

        List<FilterCondition> read = FilterAddress.Read(FilterAddress.Write(new FilterGroup { Conditions = [option, none, span] }))!.Conditions;

        Assert.Equal((false, "none"), (read[0].HasNone, Assert.Single(read[0].Values)));
        Assert.Equal((true, 0), (read[1].HasNone, read[1].Values.Count));
        Assert.True(read[2].AsksSameAs(span));
        Assert.Null(FilterAddress.Read(FilterAddress.Write(new FilterGroup { Conditions = [Span(new DateOnly(2027, 1, 2), new DateOnly(2027, 1, 1))] })));
    }

    [Theory]
    [InlineData(CustomFieldKind.Dropdown)]
    [InlineData(CustomFieldKind.Text)]
    public void A_condition_hidden_from_the_reader_is_still_one_that_can_be_saved(CustomFieldKind kind)
    {
        FilterCondition condition = Custom("Size");
        condition.CustomKind = kind;

        condition.Hide();

        Assert.True(IsValid(condition));
        Assert.False(condition.IsUnanswered);
        Assert.Empty(condition.Values);
    }

    private static bool IsValid(FilterCondition condition) => FilterRules.IsValid(new FilterGroup { Conditions = [condition] });

    private static FilterCondition Nobody(params string[] others) => new() { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [.. others], HasNone = true };

    private static FilterCondition Span(DateOnly? from, DateOnly? to) =>
        new() { Field = FilterField.DueDate, Operator = FilterOperator.Is, Date = new FilterDate { Kind = RelativeDay.Between, From = from, To = to } };

    private static FilterCondition Status(params WorkStatus[] statuses) =>
        new() { Field = FilterField.Status, Operator = FilterOperator.Is, Values = [.. statuses.Select(status => status.ToString())] };

    private static FilterCondition Assigned(string person) => new() { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [person] };

    private static FilterCondition Due(RelativeDay period) => new() { Field = FilterField.DueDate, Operator = FilterOperator.Is, Date = new FilterDate { Kind = period } };

    private static FilterCondition Custom(string name) => new() { Field = FilterField.CustomField, CustomName = name, CustomKind = CustomFieldKind.Dropdown, Operator = FilterOperator.Is, Values = ["A"] };
}
