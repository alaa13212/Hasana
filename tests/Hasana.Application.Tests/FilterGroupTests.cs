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
        Assert.False(new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.IsEmpty }.IsUnanswered);
        Assert.False(new FilterCondition { Field = FilterField.Late, Operator = FilterOperator.Is }.IsUnanswered);
    }

    private static FilterCondition Status(params WorkStatus[] statuses) =>
        new() { Field = FilterField.Status, Operator = FilterOperator.Is, Values = [.. statuses.Select(status => status.ToString())] };

    private static FilterCondition Assigned(string person) => new() { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [person] };

    private static FilterCondition Due(RelativeDay period) => new() { Field = FilterField.DueDate, Operator = FilterOperator.Is, Date = new FilterDate { Kind = period } };

    private static FilterCondition Custom(string name) => new() { Field = FilterField.CustomField, CustomName = name, CustomKind = CustomFieldKind.Dropdown, Operator = FilterOperator.Is, Values = ["A"] };
}
