using System.Linq.Expressions;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.Projects;

/// <summary>
///     Who may read a project, portfolio or goal: a workspace admin, anyone when it is Public, whoever works on the projects of its owning team,
///     and its Project members, Portfolio members or Goal members. Each condition is given in the terms of <typeparamref name="T" />.
/// </summary>
public sealed record ReaderConditions<T>(Expression<Func<T, bool>> IsWorkspaceAdmin, Expression<Func<T, bool>> IsPublic,
    Expression<Func<T, bool>> CanWorkOnTeam, Expression<Func<T, bool>> IsMember)
{
    /// <summary>Whether any of the conditions lets <typeparamref name="T" /> read.</summary>
    public Expression<Func<T, bool>> MayRead => IsWorkspaceAdmin.Or(IsPublic).Or(CanWorkOnTeam).Or(IsMember);
}
