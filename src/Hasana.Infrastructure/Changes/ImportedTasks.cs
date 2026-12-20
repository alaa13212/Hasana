namespace Hasana.Infrastructure.Changes;

/// <summary>Tasks that the load with the id <paramref name="LoadId" /> added, by their ids.</summary>
internal readonly record struct ImportedTasks(long LoadId, long[] TaskIds);
