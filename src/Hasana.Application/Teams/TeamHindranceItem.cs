using System.Linq.Expressions;
using Hasana.Domain;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Teams;

/// <summary>One of the things that keep a team from being deleted or retired, and the page it is on; <paramref name="Path" /> is null when no page shows it.</summary>
public sealed record TeamHindranceItem(string Name, string? Path)
{
    /// <summary>The item of a deleted task, as the database reads it.</summary>
    public static readonly Expression<Func<TaskItem, TeamHindranceItem>> FROM_DELETED_TASK = task => new TeamHindranceItem(task.Name, null);

    /// <summary>The item of <paramref name="thing" />, whose page is at <paramref name="path" />.</summary>
    public static TeamHindranceItem From(INamed thing, string? path) => new(thing.Name, path);
}
