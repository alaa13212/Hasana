using Hasana.Application.Refusals;
using Hasana.Domain.Teams;

namespace Hasana.Infrastructure.Teams;

/// <summary>What <see cref="TeamService" /> needs to add or change one of a team's policy rows, which stands among <paramref name="Rows" />.</summary>
internal sealed record RowSave<TRow>(IQueryable<TRow> Rows, long TeamId, long? Id, string Name, RowRefusals Refusals, Func<TRow> Create, Func<TRow, Task> ApplyAsync) where TRow : class, ITeamPolicyRow;

/// <summary>What a policy row is refused with when the row asked for does not exist, and when its name is taken.</summary>
internal readonly record struct RowRefusals(Refusal Unknown, Refusal Duplicate);
