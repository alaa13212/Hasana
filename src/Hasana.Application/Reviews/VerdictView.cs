using Hasana.Application.People;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>A verdict as the pane shows it.</summary>
/// <param name="IsStale">Whether it is an Approve given before the round's attachments last changed.</param>
public sealed record VerdictView(PersonSummary Reviewer, Verdict Verdict, string Comment, DateTimeOffset At, bool IsStale = false);
