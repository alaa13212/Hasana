using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>The <paramref name="Day" /> a Rule starts on for a date of a task, with the <paramref name="Run" /> to keep of it.</summary>
internal sealed record ComingDay(Rule Rule, DateOnly Day, RuleDateRun Run);
