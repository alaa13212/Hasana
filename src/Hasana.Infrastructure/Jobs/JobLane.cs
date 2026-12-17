namespace Hasana.Infrastructure.Jobs;

/// <summary>The jobs one lane of a worker claims: those of <paramref name="Types" />, or, when <paramref name="IsExcluding" />, all others.</summary>
internal readonly record struct JobLane(string[] Types, bool IsExcluding);
