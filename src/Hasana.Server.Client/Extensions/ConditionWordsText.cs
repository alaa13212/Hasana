using Hasana.Application.Filtering;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The conditions of a filter in words.</summary>
public static class ConditionWordsText
{
    /// <summary>What <paramref name="condition" /> says, the things it names called as <paramref name="naming" /> says.</summary>
    public static ConditionWords WordsOf(this IStringLocalizer<Strings> localizer, FilterCondition condition, ConditionNaming naming)
    {
        if (condition.IsHidden)
            return new ConditionWords(localizer["RuleSomethingPrivate"]);

        ConditionWords field = localizer.FieldOf(condition, naming);
        if (naming.IsUnansweredByField && !RuleFilter.IsComplete(condition))
            return field;

        TypedValue? typed = TypedConditions.ValueOf(condition);
        bool isFlag = FilterFields.KindOf(condition) == FilterFieldKind.Flag;
        if (isFlag && typed is not null)
            return new ConditionWords(localizer.Words(typed));

        if (isFlag && !condition.IsNo)
            return field;

        if (typed is { Words: SearchValue })
            return field.Then($": {localizer.Words(typed)}");

        if (FilterFields.IsUnary(condition.Operator))
            return field.Then($" {localizer.Name(condition.Operator)}");

        if (condition.IsUnanswered)
            return field.Then($": {localizer["FilterAnyValue"]}");

        ConditionWords start = field.Then(condition.Operator is FilterOperator.Is or FilterOperator.Contains ? ": " : $" {localizer.Name(condition.Operator)} ");
        if (condition.Date is { } date)
            return start.Then(localizer.DateText(date, naming.Calendar));

        ConditionWords words = FilterFields.ShapeOf(condition).ValueType switch
        {
            FilterValueType.Status => start.Then(localizer.Enums<WorkStatus>(condition)),
            FilterValueType.ReviewState => start.Then(localizer.Enums<ReviewState>(condition)),
            FilterValueType.DueVersusRequested => start.Then(localizer.Enums<DueVersusRequested>(condition)),
            FilterValueType.ExpectedOutcome => start.Then(localizer.Enums<ExpectedOutcome>(condition)),
            FilterValueType.ProjectKind => start.Then(localizer.Enums<ProjectKind>(condition)),
            FilterValueType.StatusUpdateValue => start with { Values = condition.Named<StatusUpdateValue>().Select(value => new ConditionValue(localizer.Name(value))).ToList() },
            { } type when FilterFields.NamedTypes.Contains(type) => start with { Values = condition.Values.Select(value => localizer.NamedValue((type, value), naming)).ToList() },
            FilterValueType.Duration => start.Then(localizer.DurationText(condition.Number() ?? 0)),
            FilterValueType.Flag => start.Then(localizer[condition.IsNo ? "FilterNo" : "FilterYes"]),
            _ => start with { Values = condition.Values.Select(value => naming.GoneTextOf is { } goneTextOf && condition.GoneOptions?.Contains(value) == true ? new ConditionValue(goneTextOf(value), IsGone: true) : new ConditionValue(value)).ToList() },
        };
        return condition.HasNone ? words with { Values = [.. words.Values, new ConditionValue(localizer.NoneItem(FilterFields.ShapeOf(condition).ValueType).Text)] } : words;
    }

    /// <summary>The day, period or span <paramref name="date" /> names, as read today by <paramref name="calendar" />; written dates whole while the calendar is null.</summary>
    public static string DateText(this IStringLocalizer<Strings> localizer, FilterDate date, WorkingCalendar? calendar) => date.Kind switch
    {
        _ when date.IsCounted => localizer.CountedDay(date),
        RelativeDay.Between => localizer.SpanText(date, calendar),
        RelativeDay.On => date.On is { } day ? localizer.ShortDate(day, calendar) : string.Empty,
        _ => localizer.Name(date.Kind),
    };

    private static ConditionWords FieldOf(this IStringLocalizer<Strings> localizer, FilterCondition condition, ConditionNaming naming)
    {
        if (condition.Field != FilterField.CustomField)
            return new ConditionWords(localizer.Name(condition.Field));

        return condition.IsFieldGone && naming.GoneTextOf is { } goneTextOf ? new ConditionWords(goneTextOf(condition.CustomName ?? string.Empty), true) { IsFieldGone = true } : new ConditionWords(condition.CustomName ?? string.Empty, true);
    }

    private static string SpanText(this IStringLocalizer<Strings> localizer, FilterDate span, WorkingCalendar? calendar)
    {
        string days = localizer.ShortDates(new DateRange(span.From, span.To), calendar);
        return span switch
        {
            { From: null } => localizer["FilterSpanUntil", days.Isolated()],
            { To: null } => localizer["FilterSpanSince", days.Isolated()],
            _ => days,
        };
    }

    private static string Enums<T>(this IStringLocalizer<Strings> localizer, FilterCondition condition) where T : struct, Enum => localizer.ListOfWords(condition.Named<T>().Select(value => localizer.Name(value)));

    private static ConditionValue NamedValue(this IStringLocalizer<Strings> localizer, (FilterValueType Type, string Value) compared, ConditionNaming naming)
    {
        (FilterValueType type, string value) = compared;
        if (value == FilterValues.ME)
            return new ConditionValue(localizer.Me(type));

        if (naming.RoleOf is { } roleOf && FilterValues.RoleIdOf(value) is { } roleId)
            return roleOf(roleId);

        if (!long.TryParse(value, out long id))
            return new ConditionValue(value);

        return naming.GoneNameOf?.Invoke(type, id) is { } gone ? new ConditionValue(gone, IsGone: true) : new ConditionValue(naming.NameOf(type, id));
    }
}
