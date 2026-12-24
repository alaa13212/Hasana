using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>A Rule that starts for a task its project lists.</summary>
internal readonly record struct RuleStart(long TaskId, Rule Rule);
