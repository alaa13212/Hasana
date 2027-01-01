using System.Globalization;
using System.Linq.Expressions;
using Hasana.Application.Filtering;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Filtering;

/// <summary>What every condition of one filter is read against.</summary>
internal sealed record FilterRun(ReadScope Scope, long? ProjectId, WorkingCalendar Calendar, IReadOnlyList<long> MyTeamIds)
{
    /// <summary>A second reader, as <see cref="FilterRequest.AlsoReadBy" />; null for none.</summary>
    public ReadScope? AlsoReadBy { private get; init; }

    private ReadScope Scope { get; } = Scope;

    /// <summary>Those of <paramref name="projects" /> that every reader may read.</summary>
    public IQueryable<Project> Readable(IQueryable<Project> projects) => ReadByAll(projects, reader => reader.Projects);

    /// <summary>Those of <paramref name="tasks" /> that every reader may read.</summary>
    public IQueryable<TaskItem> Readable(IQueryable<TaskItem> tasks) => ReadByAll(tasks, reader => reader.Tasks);

    /// <summary>Whether every reader may see a Form named.</summary>
    public Expression<Func<Form, bool>> IsFormNamed() => AlsoReadBy is { } other ? Form.IsNamedTo(Scope).And(Form.IsNamedTo(other)) : Form.IsNamedTo(Scope);

    /// <summary>The ids of the people <paramref name="condition" /> names, <see cref="FilterValues.ME" /> being the reader.</summary>
    public List<long> PeopleOf(FilterCondition condition) => condition.Values.Select(IdOf).Distinct().ToList();

    /// <summary>The ids <paramref name="condition" /> names; for a team, <see cref="FilterValues.ME" /> is every team of the reader.</summary>
    public List<long> IdsOf(FilterCondition condition)
    {
        if (FilterFields.ShapeOf(condition).ValueType != FilterValueType.Team)
            return PeopleOf(condition);

        return condition.Values.SelectMany(value => value == FilterValues.ME ? MyTeamIds : [IdOf(value)]).Distinct().ToList();
    }

    private IQueryable<T> ReadByAll<T>(IQueryable<T> items, Func<ReadScope, Expression<Func<T, bool>>> mayRead)
    {
        IQueryable<T> read = items.Where(mayRead(Scope));
        return AlsoReadBy is { } other ? read.Where(mayRead(other)) : read;
    }

    private long IdOf(string value) => value == FilterValues.ME ? Scope.PersonId : long.Parse(value, CultureInfo.InvariantCulture);
}
