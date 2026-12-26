using Hasana.Application.People;

namespace Hasana.Application.Reviews;

/// <summary>Who gives a verdict, and when.</summary>
public readonly record struct VerdictGiving(PersonSummary Reviewer, DateTimeOffset At);
