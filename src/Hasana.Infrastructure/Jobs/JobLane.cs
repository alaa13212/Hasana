namespace Hasana.Infrastructure.Jobs;

/// <summary>The jobs one lane of a worker claims: those of <paramref name="Type" />, or, when <paramref name="IsExcluding" />, all others.</summary>
internal readonly record struct JobLane(string Type, bool IsExcluding);
