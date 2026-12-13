namespace Hasana.Infrastructure.Changes;

/// <summary>A task and a project that lists it, or is to.</summary>
internal readonly record struct HomeKey(long TaskId, long ProjectId);
