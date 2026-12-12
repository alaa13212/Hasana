using Hasana.Application.People;

namespace Hasana.Application.Reviews;

/// <summary>A round of a deliverable with who asked for it and its verdicts, the first given first.</summary>
public sealed record ReviewRoundView(int Number, PersonSummary Author, DateTimeOffset SubmittedAt, IReadOnlyList<VerdictView> Verdicts);
