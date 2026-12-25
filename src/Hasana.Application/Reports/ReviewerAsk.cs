using Hasana.Domain.Reviews;

namespace Hasana.Application.Reports;

/// <summary>One asking a reviewer table counts: whom it stands under, the first ask of its review or decision, and its times.</summary>
public readonly record struct ReviewerAsk(Reviewer Reviewer, long FirstAskId, AskTimes Times);
