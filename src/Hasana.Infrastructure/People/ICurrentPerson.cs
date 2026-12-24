using Hasana.Application.Refusals;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.People;

/// <summary>The person the current request's session belongs to.</summary>
internal interface ICurrentPerson
{
    /// <summary>The session's person when they are an active workspace admin; otherwise refuses with <see cref="Refusal.NotWorkspaceAdmin" />.</summary>
    Task<Person> GetWorkspaceAdminAsync(CancellationToken cancellationToken);

    /// <summary>As <see cref="GetWorkspaceAdminAsync(CancellationToken)" />, refusing with <paramref name="refusal" />.</summary>
    Task<Person> GetWorkspaceAdminAsync(Refusal refusal, CancellationToken cancellationToken);

    /// <summary>Whether the session's person is an active workspace admin.</summary>
    Task<bool> IsWorkspaceAdminAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Saves the changes in the context while the session's person is held as an active workspace admin; otherwise saves nothing
    ///     and refuses with <see cref="Refusal.NotWorkspaceAdmin" />. Inside an open transaction it joins that transaction.
    /// </summary>
    Task SaveAsWorkspaceAdminAsync(CancellationToken cancellationToken);

    /// <summary>As <see cref="SaveAsWorkspaceAdminAsync(CancellationToken)" />, refusing with <paramref name="refusal" />.</summary>
    Task SaveAsWorkspaceAdminAsync(Refusal refusal, CancellationToken cancellationToken);
}
