using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Reviews;

/// <summary>The Decision requests to withdraw, and when.</summary>
internal readonly record struct Withdrawal(IEnumerable<DecisionRequest> DecisionRequests, DateTimeOffset At);
