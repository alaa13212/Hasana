using Hasana.Domain.People;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>The job that runs the Rules a change <paramref name="SetOffBy" /> made to a task started.</summary>
/// <param name="RuleIds">The Rules, in the order they run.</param>
/// <param name="ProgressId">The id of the <see cref="RuleProgress" /> that keeps how far the job has come.</param>
public sealed record RunRules(long TaskId, long[] RuleIds, Maker SetOffBy, Guid ProgressId);
