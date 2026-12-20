using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Inbox;

/// <summary>
///     A change to what supersedes task Decisions: <see cref="NoticeKind.DecisionSuperseded" /> or <see cref="NoticeKind.DecisionStandsAgain" />,
///     for the decided <paramref name="Requests" />, read with their rounds and tasks.
/// </summary>
internal sealed record SupersedingNotice(NoticeKind Kind, IReadOnlyList<DecisionRequest> Requests);
