using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Filtering;

/// <summary>Counts the values of a field that tasks have, as the conditions on the field read them on the page of one project.</summary>
internal interface IHeldValues
{
    /// <summary>How many of the tasks of <paramref name="homes" />, all in the project of the page, have each thing in <paramref name="field" />, and null how many have none; one value may come in parts to add up.</summary>
    IQueryable<HeldCount<long?>> CountThings(IQueryable<TaskHome> homes, CountedField field);

    /// <summary>As <see cref="CountThings" />, by the names in lower case of the options of the Dropdown field <paramref name="field" /> names.</summary>
    IQueryable<HeldCount<string?>> CountOptions(IQueryable<TaskHome> homes, CountedField field);
}
