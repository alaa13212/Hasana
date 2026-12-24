using Hasana.Domain.Tasks;

namespace Hasana.Application.MyWork;

/// <summary>What opening or closing a fold of one's own My Tasks asks: the section it is in, null for Recently assigned, which fold or the whole group, and whether it stays open.</summary>
public sealed class FoldMyTasksForm
{
    public long? SectionId { get; set; }

    public MyTaskFoldKind Fold { get; set; }

    public bool IsOpen { get; set; }
}
