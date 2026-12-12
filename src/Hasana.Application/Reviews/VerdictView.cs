using Hasana.Application.People;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>A verdict as the pane shows it.</summary>
public sealed record VerdictView(PersonSummary Reviewer, Verdict Verdict, string Comment, DateTimeOffset At);
