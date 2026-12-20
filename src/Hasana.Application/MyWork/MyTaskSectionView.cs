using Hasana.Domain.Tasks;

namespace Hasana.Application.MyWork;

/// <summary>One of a person's own sections of Your move, with the tasks they keep in it, in order.</summary>
public sealed record MyTaskSectionView(long Id, string Name, IReadOnlyList<MyTaskRow> Tasks)
{
    /// <summary>The view of <paramref name="section" /> holding <paramref name="tasks" />.</summary>
    public static MyTaskSectionView From(MyTaskSection section, IReadOnlyList<MyTaskRow> tasks) => new(section.Id, section.Name, tasks);
}
