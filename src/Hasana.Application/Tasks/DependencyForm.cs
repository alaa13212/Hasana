using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What adding or retyping a dependency asks: the dependency and its type.</summary>
public sealed class DependencyForm : DependencyLinkForm
{
    public DependencyType Type { get; set; }
}
