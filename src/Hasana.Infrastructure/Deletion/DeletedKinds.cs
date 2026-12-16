using Hasana.Application.Deletion;

namespace Hasana.Infrastructure.Deletion;

internal sealed class DeletedKinds(IEnumerable<IDeletedKindHandler> handlers) : IDeletedKinds
{
    public IReadOnlyList<IDeletedKindHandler> All { get; } = handlers.OrderBy(handler => handler.Kind == DeletedKind.Project ? 0 : 1).ThenBy(handler => handler.Kind).ToList();

    public IDeletedKindHandler Of(DeletedKind kind) => All.Single(handler => handler.Kind == kind);
}
