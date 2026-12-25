using System.Linq.Expressions;
using Hasana.Domain;

namespace Hasana.Application.Filtering;

/// <summary>A team, project or section a condition can name, a team a Rule can name, or a team or section a Form can send to.</summary>
public sealed record FilterChoice(long Id, string Name) : INamed
{
    /// <summary>The choice of an item, as the database reads it.</summary>
    public static Expression<Func<TItem, FilterChoice>> FromItem<TItem>() where TItem : class, INamed => item => new FilterChoice(item.Id, item.Name);

    /// <summary>The choice of <paramref name="item" />, called <paramref name="name" />.</summary>
    public static FilterChoice Of(INamed item, string name) => new(item.Id, name);

    /// <summary>The choice of <paramref name="item" />.</summary>
    public static FilterChoice From(INamed item) => new(item.Id, item.Name);
}
