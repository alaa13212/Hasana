using System.Linq.Expressions;
using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>A task row and the id of the group it falls in, null when it falls in none.</summary>
internal sealed record GroupedTaskRow(long? GroupId, TaskRow Row)
{
    /// <summary>A row in the group with the id, as the database reads it.</summary>
    public static readonly Expression<Func<long?, TaskRow, GroupedTaskRow>> IN_GROUP = (groupId, row) => new GroupedTaskRow(groupId, row);
}
