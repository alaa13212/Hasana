namespace Hasana.Application.Filtering;

/// <summary>The conditions behind each ready-made filter.</summary>
public static class ReadyFilters
{
    /// <summary>The filter <paramref name="ready" /> stands for, which the builder then shows and changes like any other.</summary>
    public static FilterGroup Of(ReadyFilter ready)
    {
        (FilterField field, string value) = ready switch
        {
            ReadyFilter.WaitingOnMe => (FilterField.WhoMustAct, FilterValues.ME),
            ReadyFilter.RequestedByMe => (FilterField.Requester, FilterValues.ME),
            ReadyFilter.InMyTeamsIntake => (FilterField.Intake, FilterValues.ME),
            ReadyFilter.Late => (FilterField.Late, FilterValues.YES),
            _ => (FilterField.StaleApprovals, FilterValues.YES),
        };
        return new FilterGroup { Conditions = [new FilterCondition { Field = field, Operator = FilterOperator.Is, Values = [value] }] };
    }
}
