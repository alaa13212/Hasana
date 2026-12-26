using Hasana.Application.Deletion;

namespace Hasana.Infrastructure.Deletion;

/// <summary>The handlers of every kind of deleted item.</summary>
internal interface IDeletedKinds
{
    /// <summary>The handlers, projects first, then tasks, goals, Forms, project templates, Task templates, attachments and comments.</summary>
    IReadOnlyList<IDeletedKindHandler> All { get; }

    /// <summary>The handler of <paramref name="kind" />.</summary>
    IDeletedKindHandler Of(DeletedKind kind);
}
