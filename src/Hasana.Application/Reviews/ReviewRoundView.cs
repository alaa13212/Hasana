namespace Hasana.Application.Reviews;

/// <summary>A round of a review with its verdicts, the first given first.</summary>
public sealed record ReviewRoundView(int Number, DateTimeOffset SubmittedAt, IReadOnlyList<VerdictView> Verdicts);
