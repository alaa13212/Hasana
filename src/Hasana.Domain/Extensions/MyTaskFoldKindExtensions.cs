using Hasana.Domain.Tasks;

namespace Hasana.Domain.Extensions;

public static class MyTaskFoldKindExtensions
{
    /// <summary>Whether a fold of the kind is open until the person turns it: a whole group is, a part at a group's foot is not.</summary>
    public static bool IsOpenAtFirst(this MyTaskFoldKind kind) => kind == MyTaskFoldKind.WholeGroup;
}
