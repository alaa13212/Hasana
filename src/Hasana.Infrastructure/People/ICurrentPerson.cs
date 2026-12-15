using Hasana.Application.Refusals;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.People;

/// <summary>The person the current request's session belongs to.</summary>
internal interface ICurrentPerson
{
    /// <summary>The session's person when they are a workspace admin; otherwise refuses with <see cref="Refusal.NotWorkspaceAdmin" />.</summary>
    Task<Person> GetWorkspaceAdminAsync(CancellationToken cancellationToken);

    /// <summary>Whether the session's person is a workspace admin.</summary>
    Task<bool> IsWorkspaceAdminAsync(CancellationToken cancellationToken);
}
