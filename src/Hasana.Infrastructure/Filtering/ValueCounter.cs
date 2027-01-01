using System.Globalization;
using System.Linq.Expressions;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Filtering;

internal sealed class ValueCounter(HasanaDbContext db, IVisibility visibility, IProjectListHomes lists, IFilterRuns runs, ITaskFiltering filtering, IHeldValues heldValues) : IValueCounter
{
    public async Task<FilterValueCounts> CountAsync(Project project, ValueCountForm form, CancellationToken cancellationToken)
    {
        FilterCondition field = form.Field;
        FilterGroup where = form.Page.Where ?? new FilterGroup();
        FilterRules.EnforceTasks(where);
        if (!FilterValueCounts.IsCounted(field) || form.Dates.Exists(date => date is null or { IsUnwritten: true }))
            throw new RefusedException(Refusal.InvalidFilter);

        FilterGroup others = new() { IsAny = where.IsAny, Conditions = where.Conditions.Where(condition => !condition.IsOnFieldOf(field)).ToList(), Groups = where.Groups };
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        FilterRun run = await runs.StartAsync(new FilterRequest(others, scope, project.Id), cancellationToken);
        CountedField counted = new(field, run);
        CountedList list = new(
            db.TaskHomes.Where(home => home.ProjectId == project.Id),
            others,
            await filtering.CompileAsync(others, run, cancellationToken),
            await lists.ReadCompletionAsync(new ProjectListRequest(project, form.Page, scope), cancellationToken));

        if (counted.Shape.ValueType == FilterValueType.Option)
            return FilterValueCounts.OfHeld(await HeldAsync(list, homes => heldValues.CountOptions(homes, counted), cancellationToken));

        if (counted.Shape.Kind == FilterFieldKind.Choice)
            return FilterValueCounts.OfHeld(WithMine(await HeldAsync(list, homes => heldValues.CountThings(homes, counted), cancellationToken), counted));

        List<FilterCondition> asked = AskedOf(counted, form.Dates);
        List<Expression<Func<TaskItem, bool>>> tests = new();
        foreach (FilterCondition value in asked)
            tests.Add(list.ShownBy(value, await filtering.CompileAsync(new FilterGroup { Conditions = [value] }, run, cancellationToken) ?? throw new RefusedException(Refusal.InvalidFilter)));

        return FilterValueCounts.OfAsked(asked, await TestAsync(list, tests, cancellationToken));
    }

    /// <summary>A condition on each value of <paramref name="field" />, a date field's being <paramref name="dates" /> and no date.</summary>
    private static List<FilterCondition> AskedOf(CountedField field, IReadOnlyList<FilterDate> dates)
    {
        List<FilterCondition> asked = field.Shape.Kind switch
        {
            FilterFieldKind.Date => [.. dates.Select(date => field.Asked(condition => condition.Date = date)), field.Asked(condition => condition.Operator = FilterOperator.IsEmpty)],
            FilterFieldKind.Flag => [field.Asked(condition => condition.IsNo = false), field.Asked(condition => condition.IsNo = true)],
            _ => NamesOf(field.Shape.ValueType).Select(name => field.Asked(condition => condition.Values = [name])).ToList(),
        };
        FilterRules.EnforceTasks(new FilterGroup { Conditions = asked });
        return asked;
    }

    private static string[] NamesOf(FilterValueType type) => type switch
    {
        FilterValueType.Status => Enum.GetNames<WorkStatus>(),
        FilterValueType.ReviewState => Enum.GetNames<ReviewState>(),
        FilterValueType.DueVersusRequested => Enum.GetNames<DueVersusRequested>(),
        FilterValueType.ExpectedOutcome => Enum.GetNames<ExpectedOutcome>(),
        _ => throw new RefusedException(Refusal.InvalidFilter),
    };

    /// <summary>The numbers of <paramref name="held" />, with those of the reader or their teams under <see cref="FilterValues.ME" /> where <paramref name="field" /> takes it.</summary>
    private static HeldValueNumbers WithMine(HeldValueNumbers held, CountedField field)
    {
        if (field.Shape.ValueType is not (FilterValueType.Person or FilterValueType.Team))
            return held;

        int mine = field.Run.IdsOf(field.Asked(condition => condition.Values = [FilterValues.ME])).Sum(id => held.ByValue.GetValueOrDefault(id.ToInvariantString()));
        return held with { ByValue = new Dictionary<string, int>(held.ByValue) { [FilterValues.ME] = mine } };
    }

    /// <summary>How many tasks of <paramref name="list" /> meet each of <paramref name="tests" />, which <see cref="FilterRules.MAX_PARTS" /> keeps below the 64 bits that note them.</summary>
    private static async Task<int[]> TestAsync(CountedList list, IReadOnlyList<Expression<Func<TaskItem, bool>>> tests, CancellationToken cancellationToken)
    {
        Expression<Func<TaskItem, long>> met = tests.Index().Aggregate((Expression<Func<TaskItem, long>>)(_ => 0L), (sum, test) => sum.Plus(test.Item, 1L << test.Index));
        IQueryable<TaskHome> homes = list is { IsAny: false, Passes: { } passes } ? list.Homes.WherePart(home => home.Task, passes) : list.Homes;
        List<HeldCount<long>> counts = await homes.Select(home => home.Task).Select(met).GroupBy(places => places)
            .Select(group => new HeldCount<long> { Value = group.Key, IsAlways = false, Count = group.Count() }).ToListAsync(cancellationToken);
        return tests.Select((_, place) => counts.Where(count => (count.Value & (1L << place)) != 0).Sum(count => count.Count)).ToArray();
    }

    /// <summary>How many tasks the page shows with each value that <paramref name="count" /> finds on the homes it is given.</summary>
    private static async Task<HeldValueNumbers> HeldAsync<TValue>(CountedList list, Func<IQueryable<TaskHome>, IQueryable<HeldCount<TValue>>> count, CancellationToken cancellationToken)
    {
        IQueryable<TaskHome> shown = list.ShownWith(new FilterCondition()) is { } test ? list.Homes.WherePart(home => home.Task, test) : list.Homes;
        IQueryable<HeldCount<TValue>> query = count(list.Passes is not { } passes ? shown : shown.WherePart(home => home.Task, list.IsAny ? passes.Not() : passes));
        if (list is { IsAny: true, Passes: { } always })
            query = query.Concat(shown.WherePart(home => home.Task, always).GroupBy(_ => 1).Select(group => new HeldCount<TValue> { Value = default!, IsAlways = true, Count = group.Count() }));

        List<HeldCount<TValue>> counts = await query.ToListAsync(cancellationToken);
        ILookup<string?, HeldCount<TValue>> byValue = counts.Where(held => !held.IsAlways).ToLookup(held => held.Value is null ? null : Convert.ToString(held.Value, CultureInfo.InvariantCulture));
        return new HeldValueNumbers(
            byValue.Where(held => held.Key is not null).ToDictionary(held => held.Key!, held => held.Sum(value => value.Count)),
            byValue[null].Sum(held => held.Count),
            counts.Where(held => held.IsAlways).Sum(held => held.Count));
    }

    /// <summary>The tasks a project lists, under a filter without the field counted.</summary>
    /// <param name="Passes">The test of <paramref name="Others" />; null when they ask nothing.</param>
    private sealed record CountedList(IQueryable<TaskHome> Homes, FilterGroup Others, Expression<Func<TaskItem, bool>>? Passes, ListCompletion Completion)
    {
        /// <summary>Whether passing the other conditions is enough.</summary>
        public bool IsAny => Others.IsAny;

        /// <summary>The tasks the completion filter shows once <paramref name="value" /> is in the filter; null for every task.</summary>
        public Expression<Func<TaskItem, bool>>? ShownWith(FilterCondition value) => Completion.ShownBy(AskedCompletion.Applied(Completion.Filter, Others.Joined(value)));

        /// <summary>The tasks the page shows with <paramref name="value" /> in the filter, <paramref name="has" /> being those that have it; the other conditions are left to the caller where every one has to hold.</summary>
        public Expression<Func<TaskItem, bool>> ShownBy(FilterCondition value, Expression<Func<TaskItem, bool>> has)
        {
            Expression<Func<TaskItem, bool>> passing = this is { IsAny: true, Passes: { } passes } ? passes.Or(has) : has;
            return ShownWith(value) is { } shown ? shown.And(passing) : passing;
        }
    }
}
