using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;

namespace Hasana.Server.Client.Components;

/// <summary>A round of a deliverable being submitted or, with a verdict, answered.</summary>
public sealed record ReviewStep(string Deliverable, ReviewRoundView Round, VerdictView? Verdict = null, VerdictNames? Names = null);
