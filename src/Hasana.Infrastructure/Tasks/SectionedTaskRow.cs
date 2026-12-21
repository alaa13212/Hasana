using System.Linq.Expressions;
using Hasana.Application.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>A task row and the id of the section it sits in, null when it sits in none.</summary>
internal sealed record SectionedTaskRow(long? SectionId, TaskRow Row)
{
    /// <summary>A row in the section with the id, as the database reads it.</summary>
    public static readonly Expression<Func<long?, TaskRow, SectionedTaskRow>> IN_SECTION = (sectionId, row) => new SectionedTaskRow(sectionId, row);
}
