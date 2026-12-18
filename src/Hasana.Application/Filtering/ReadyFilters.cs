namespace Hasana.Application.Filtering;

/// <summary>The conditions behind each ready-made filter.</summary>
public static class ReadyFilters
{
    /// <summary>The filter <paramref name="ready" /> stands for, which the builder then shows and changes like any other.</summary>
    public static FilterGroup Of(ReadyFilter ready)
    {
        FilterCondition condition = ready switch
        {
            ReadyFilter.WaitingOnMe => Mine(FilterField.WhoMustAct),
            ReadyFilter.RequestedByMe => Mine(FilterField.Requester),
            ReadyFilter.InMyTeamsIntake => Mine(FilterField.Intake),
            ReadyFilter.Late => new FilterCondition { Field = FilterField.Late, Operator = FilterOperator.Is },
            _ => new FilterCondition { Field = FilterField.StaleApprovals, Operator = FilterOperator.Is },
        };
        return new FilterGroup { Conditions = [condition] };
    }

    private static FilterCondition Mine(FilterField field) => new() { Field = field, Operator = FilterOperator.Is, Values = [FilterValues.ME] };
}
