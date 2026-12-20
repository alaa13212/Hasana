using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What adding or retyping a dependency asks: the dependency and its type.</summary>
public sealed class DependencyForm : DependencyLinkForm
{
    public DependencyType Type { get; set; }

    /// <summary>Whether the Requester and leads are told of the shifts it makes only once <see cref="ITaskDateService.CloseDateChangeAsync" /> is called or the Undo token expires.</summary>
    public bool IsNoticeHeld { get; set; }
}
