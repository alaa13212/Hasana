namespace Hasana.Infrastructure.Changes;

/// <summary>Projects that the load with the id <paramref name="LoadId" /> added, by their ids.</summary>
internal readonly record struct ImportedProjects(long LoadId, long[] ProjectIds);
